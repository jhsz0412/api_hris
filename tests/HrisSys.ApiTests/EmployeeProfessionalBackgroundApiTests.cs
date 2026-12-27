using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Identity.Application.DTOs;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Organization.Application.DTOs;
using Organization.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class EmployeeProfessionalBackgroundApiTests : WebApplicationFactory<Program>
{
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString() + Guid.NewGuid().ToString("N"));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
            services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "-organization"));
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
        });
    }

    private HttpClient CreateBrowserClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        client.DefaultRequestHeaders.Add("X-Company-Id", "11111111-1111-1111-1111-111111111111");
        return client;
    }

    private async Task<HttpClient> StartAsync()
    {
        var client = CreateBrowserClient();
        using var scope = Services.CreateScope();
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
            new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        await LoginAsync(client, "administrator", password);
        return client;
    }

    private static async Task LoginAsync(HttpClient client, string username, string password)
    {
        var login = await client.PostAsJsonAsync("/api/users/login", new { username, password });
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
    }

    private static async Task<EmployeeResponse> CreateEmployeeAsync(HttpClient admin, string number,
        Guid departmentId)
    {
        var response = await admin.PostAsJsonAsync("/api/organization/employees", new
        {
            employeeNumber = number,
            firstName = number,
            lastName = "Professional",
            departmentId,
            positionId = OrganizationSeeder.HrOfficerPositionId,
            employmentTypeId = OrganizationSeeder.PermanentTypeId,
            employmentStatusId = OrganizationSeeder.ActiveStatusId,
            originalHireDate = "2020-01-01",
            currentEmploymentStartDate = "2020-01-01"
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<UserResponse> CreateUserAsync(HttpClient admin, string username, Guid employeeId)
    {
        var response = await admin.PostAsJsonAsync("/api/users", new { username, password, employeeId });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
    }

    private static async Task<RoleResponse> CreateRoleAsync(HttpClient admin, string name, params Guid[] permissionIds)
    {
        var create = await admin.PostAsJsonAsync("/api/roles", new { name });
        create.EnsureSuccessStatusCode();
        var role = (await create.Content.ReadFromJsonAsync<RoleResponse>())!;
        var permissions = await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
            new { ids = permissionIds, rowVersion = role.RowVersion });
        permissions.EnsureSuccessStatusCode();
        return role;
    }

    private static async Task AssignRoleAsync(HttpClient admin, UserResponse user, Guid roleId, params object[] scopes)
    {
        var response = await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles",
            new { assignments = new[] { new { roleId, scopes } }, rowVersion = user.RowVersion });
        response.EnsureSuccessStatusCode();
    }

    private static string Day(int offsetFromToday) =>
        DateOnly.FromDateTime(DateTime.UtcNow).AddDays(offsetFromToday).ToString("yyyy-MM-dd");

    [Fact]
    public async Task ProfessionalBackgroundEndpointsSupportCrudValidationConflictsAndAuthorization()
    {
        using var admin = await StartAsync();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var readId = permissions.Single(p => p.Code == "employees.read").Id;
        var manageId = permissions.Single(p => p.Code == "employees.manage").Id;
        var privateId = permissions.Single(p => p.Code == "employees.private").Id;

        var target = await CreateEmployeeAsync(admin, "PROF-P8-API-01", OrganizationSeeder.HrDepartmentId);
        var other = await CreateEmployeeAsync(admin, "PROF-P8-API-02", OrganizationSeeder.AdminDepartmentId);
        var baseUrl = $"/api/organization/employees/{target.Id}";

        // Unauthenticated callers are rejected.
        using var anonymous = CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(
            $"{baseUrl}/education", new { educationLevel = "College", school = "State University",
                startDate = "2010-06-01", endDate = "2014-03-31" })).StatusCode);

        // Create each professional section, validating normalization and computed license flags.
        var educationResponse = await admin.PostAsJsonAsync($"{baseUrl}/education", new
        {
            educationLevel = "  College  ",
            school = "  State University  ",
            degree = "  BS Accountancy  ",
            startDate = "2010-06-01",
            endDate = "2014-03-31",
            honors = "  Cum Laude  "
        });
        educationResponse.EnsureSuccessStatusCode();
        var withEducation = (await educationResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        var education = Assert.Single(withEducation.Education);
        Assert.Equal("College", education.EducationLevel);
        Assert.Equal("State University", education.School);
        Assert.Equal("Cum Laude", education.Honors);

        var workResponse = await admin.PostAsJsonAsync($"{baseUrl}/work-experiences", new
        {
            employer = "Acme Corp", position = "Accountant", startDate = "2015-01-05", endDate = "2019-12-31",
            responsibilities = "General ledger"
        });
        workResponse.EnsureSuccessStatusCode();
        var work = Assert.Single((await workResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!.WorkExperiences);
        Assert.Equal("Acme Corp", work.Employer);

        var eligibilityResponse = await admin.PostAsJsonAsync($"{baseUrl}/eligibilities", new
        {
            eligibilityType = "Career Service Professional", rating = "85.50", examinationDate = "2016-08-14",
            licenseReference = "CSC-2016-001"
        });
        eligibilityResponse.EnsureSuccessStatusCode();
        var eligibility = Assert.Single(
            (await eligibilityResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!.Eligibilities);
        Assert.Equal("85.50", eligibility.Rating);

        var licenseResponse = await admin.PostAsJsonAsync($"{baseUrl}/licenses", new
        {
            licenseName = "Certified Public Accountant", licenseNumber = "CPA-123456",
            issuingAuthority = "Professional Regulation Commission", issueDate = "2020-01-01",
            expirationDate = Day(-1)
        });
        licenseResponse.EnsureSuccessStatusCode();
        var withLicense = (await licenseResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        var license = Assert.Single(withLicense.Licenses);
        Assert.True(license.IsExpired);
        Assert.False(license.IsExpiringSoon);
        var expiringResponse = await admin.PostAsJsonAsync($"{baseUrl}/licenses", new
        {
            licenseName = "Tax Practitioner", licenseNumber = "TP-654321",
            issuingAuthority = "Professional Regulation Commission", issueDate = Day(-30),
            expirationDate = Day(10)
        });
        expiringResponse.EnsureSuccessStatusCode();
        var withExpiring = (await expiringResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        var expiring = withExpiring.Licenses.Single(x => x.LicenseNumber == "TP-654321");
        Assert.False(expiring.IsExpired);
        Assert.True(expiring.IsExpiringSoon);

        var trainingResponse = await admin.PostAsJsonAsync($"{baseUrl}/trainings", new
        {
            trainingTitle = "Leadership Seminar", provider = "Civil Service Commission",
            startDate = "2021-05-03", endDate = "2021-05-05", trainingHours = 24.5m
        });
        trainingResponse.EnsureSuccessStatusCode();
        var training = Assert.Single(
            (await trainingResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!.Trainings);
        Assert.Equal(24.5m, training.TrainingHours);

        var skillResponse = await admin.PostAsJsonAsync($"{baseUrl}/skills", new
        {
            skillName = "Financial Reporting", category = "Technical", proficiency = "Advanced"
        });
        skillResponse.EnsureSuccessStatusCode();
        Assert.Single((await skillResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!.Skills);

        var referenceResponse = await admin.PostAsJsonAsync($"{baseUrl}/references", new
        {
            referenceName = "Jane Doe", relationship = "Former Supervisor",
            contactDetails = "jane@example.com / +63 917 555 0100"
        });
        referenceResponse.EnsureSuccessStatusCode();
        Assert.Single((await referenceResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!.References);

        // The full profile exposes all seven sections over GET.
        var profile = (await admin.GetFromJsonAsync<EmployeeProfileResponse>($"{baseUrl}/profile"))!;
        Assert.Single(profile.Education);
        Assert.Single(profile.WorkExperiences);
        Assert.Single(profile.Eligibilities);
        Assert.Equal(2, profile.Licenses.Length);
        Assert.Single(profile.Trainings);
        Assert.Single(profile.Skills);
        Assert.Single(profile.References);

        // Duplicate license numbers and skill names conflict; stale versions also conflict.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"{baseUrl}/licenses", new
        {
            licenseName = "Duplicate", licenseNumber = "CPA-123456",
            issuingAuthority = "Professional Regulation Commission", issueDate = "2021-01-01"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"{baseUrl}/skills", new
        {
            skillName = "Financial Reporting", category = "Technical", proficiency = "Expert"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"{baseUrl}/licenses/{license.Id}", new
        {
            licenseName = "Certified Public Accountant", licenseNumber = "CPA-123456",
            issuingAuthority = "Professional Regulation Commission", issueDate = "2020-01-01",
            expirationDate = Day(-1), rowVersion = new byte[] { 9 }
        })).StatusCode);

        // Validation failures return 400.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{baseUrl}/education", new
        {
            educationLevel = "College", school = "State University", startDate = "2014-01-01",
            endDate = "2013-01-01"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{baseUrl}/trainings", new
        {
            trainingTitle = "Invalid", provider = "Provider", startDate = "2021-05-03", trainingHours = 0
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{baseUrl}/eligibilities", new
        {
            eligibilityType = "Career Service Professional", examinationDate = Day(1)
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{baseUrl}/licenses", new
        {
            licenseName = "Invalid Dates", licenseNumber = "CPA-BAD",
            issuingAuthority = "Professional Regulation Commission", issueDate = "2020-01-02",
            expirationDate = "2020-01-01"
        })).StatusCode);

        // Update and delete a record with optimistic concurrency.
        var updateEducation = await admin.PutAsJsonAsync($"{baseUrl}/education/{education.Id}", new
        {
            educationLevel = "College", school = "State University", degree = "BS Accountancy",
            startDate = "2010-06-01", endDate = "2014-03-31", honors = "Magna Cum Laude",
            rowVersion = education.RowVersion
        });
        updateEducation.EnsureSuccessStatusCode();
        var updated = (await updateEducation.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        var editedEducation = updated.Education.Single(x => x.Id == education.Id);
        Assert.Equal("Magna Cum Laude", editedEducation.Honors);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"{baseUrl}/education/{education.Id}", new
        {
            educationLevel = "College", school = "State University", startDate = "2010-06-01",
            rowVersion = new byte[] { 9 }
        })).StatusCode);

        var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, $"{baseUrl}/education/{education.Id}")
        {
            Content = JsonContent.Create(new { rowVersion = editedEducation.RowVersion })
        };
        var deleteResponse = await admin.SendAsync(deleteRequest);
        deleteResponse.EnsureSuccessStatusCode();
        Assert.DoesNotContain((await deleteResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!.Education,
            x => x.Id == education.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.SendAsync(new HttpRequestMessage(HttpMethod.Delete,
            $"{baseUrl}/skills/{Guid.NewGuid()}") { Content = JsonContent.Create(new { rowVersion = new byte[] { 1 } }) }))
            .StatusCode);

        // Read-only + private users can read professional sections but cannot write them.
        var reader = await CreateUserAsync(admin, "profbgreader", target.Id);
        var readerRole = await CreateRoleAsync(admin, "ProfessionalReader", readId, privateId);
        await AssignRoleAsync(admin, reader, readerRole.Id, new { scopeType = ScopeType.Organization });
        using var readerClient = CreateBrowserClient();
        await LoginAsync(readerClient, "profbgreader", password);
        Assert.Equal(HttpStatusCode.OK, (await readerClient.GetAsync($"{baseUrl}/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await readerClient.PostAsJsonAsync($"{baseUrl}/skills", new
        {
            skillName = "Denied", category = "Technical", proficiency = "Advanced"
        })).StatusCode);

        // Writers without employees.private cannot write professional sections either.
        var writer = await CreateUserAsync(admin, "profbgwriter", target.Id);
        var writerRole = await CreateRoleAsync(admin, "ProfessionalWriter", readId, manageId);
        await AssignRoleAsync(admin, writer, writerRole.Id, new { scopeType = ScopeType.Organization });
        using var writerClient = CreateBrowserClient();
        await LoginAsync(writerClient, "profbgwriter", password);
        Assert.Equal(HttpStatusCode.Forbidden, (await writerClient.PostAsJsonAsync($"{baseUrl}/skills", new
        {
            skillName = "Denied", category = "Technical", proficiency = "Advanced"
        })).StatusCode);

        // Department-scoped managers cannot write out-of-scope employees (404).
        var scoped = await CreateUserAsync(admin, "profbgscoped", target.Id);
        var scopedWriteRole = await CreateRoleAsync(admin, "ProfessionalScopedWriter", manageId, privateId);
        var scopedReadRole = await CreateRoleAsync(admin, "ProfessionalScopedReader", readId);
        var scopedAssignment = await admin.PutAsJsonAsync($"/api/users/{scoped.Id}/roles", new
        {
            assignments = new[]
            {
                new { roleId = scopedWriteRole.Id, scopes = new object[] { new { scopeType = ScopeType.Organization } } },
                new
                {
                    roleId = scopedReadRole.Id,
                    scopes = new object[]
                    {
                        new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId }
                    }
                }
            },
            rowVersion = scoped.RowVersion
        });
        scopedAssignment.EnsureSuccessStatusCode();
        using var scopedClient = CreateBrowserClient();
        await LoginAsync(scopedClient, "profbgscoped", password);
        Assert.Equal(HttpStatusCode.OK, (await scopedClient.PostAsJsonAsync($"{baseUrl}/skills", new
        {
            skillName = "Scoped Skill", category = "Technical", proficiency = "Advanced"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await scopedClient.PostAsJsonAsync(
            $"/api/organization/employees/{other.Id}/skills", new
            {
                skillName = "Out Of Scope", category = "Technical", proficiency = "Advanced"
            })).StatusCode);

        // Archived employees stay readable but reject professional background writes.
        var archiveVersion = (await admin.GetFromJsonAsync<EmployeeResponse>(
            $"/api/organization/employees/{target.Id}"))!.RowVersion;
        var archive = await admin.PostAsJsonAsync($"/api/organization/employees/{target.Id}/archive",
            new { rowVersion = archiveVersion });
        archive.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{baseUrl}/references", new
        {
            referenceName = "Blocked", relationship = "Friend", contactDetails = "blocked@example.com"
        })).StatusCode);
        var archivedProfile = (await admin.GetFromJsonAsync<EmployeeProfileResponse>($"{baseUrl}/profile"))!;
        Assert.True(archivedProfile.IsArchived);
        Assert.Single(archivedProfile.References);
    }
}
