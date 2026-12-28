using System.Globalization;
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

public sealed class Phase12IntegrationTests : WebApplicationFactory<Program>
{
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();
    private readonly string storageRoot = Path.Combine(Path.GetTempPath(), "hrissys-p12-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString() + Guid.NewGuid().ToString("N"));
        builder.UseSetting("Documents:StoragePath", storageRoot);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
            services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "-organization"));
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(storageRoot))
        {
            try { Directory.Delete(storageRoot, true); } catch { }
        }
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
        Guid departmentId, Guid positionId, string? dateOfBirth = null)
    {
        var response = await admin.PostAsJsonAsync("/api/organization/employees", new
        {
            employeeNumber = number,
            firstName = "Emp",
            lastName = number,
            dateOfBirth,
            sexCode = dateOfBirth is null ? null : "M",
            civilStatusCode = dateOfBirth is null ? null : "S",
            nationalityCode = dateOfBirth is null ? null : "PHL",
            departmentId,
            positionId,
            employmentTypeId = OrganizationSeeder.PermanentTypeId,
            employmentStatusId = OrganizationSeeder.ActiveStatusId,
            originalHireDate = "2020-01-01",
            currentEmploymentStartDate = "2020-01-01"
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private async Task<UserResponse> CreateUserAsync(HttpClient admin, string username, Guid? employeeId = null)
    {
        var response = await admin.PostAsJsonAsync("/api/users", new { username, password, employeeId });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
    }

    private static async Task<RoleResponse> CreateRoleAsync(HttpClient admin, string name, params Guid[] permissionIds)
    {
        var response = await admin.PostAsJsonAsync("/api/roles", new { name });
        response.EnsureSuccessStatusCode();
        var role = (await response.Content.ReadFromJsonAsync<RoleResponse>())!;
        if (permissionIds.Length > 0)
        {
            var grant = await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions", new { ids = permissionIds });
            grant.EnsureSuccessStatusCode();
        }
        return role;
    }

    private static async Task AssignRolesAsync(HttpClient admin, UserResponse user, params object[] assignments)
    {
        var response = await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles", new
        {
            assignments,
            rowVersion = user.RowVersion
        });
        response.EnsureSuccessStatusCode();
    }

    private static async Task<EmployeeDocumentResponse> UploadPdfAsync(HttpClient admin, Guid employeeId, Guid docTypeId,
        string fileName)
    {
        using var form = new MultipartFormDataContent();
        var bytes = "%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF\n"u8.ToArray();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(fileContent, "file", fileName);
        form.Add(new StringContent(docTypeId.ToString()), "documentTypeId");
        var response = await admin.PostAsync($"/api/organization/employees/{employeeId}/documents", form);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
    }

    private static string Today() => DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [Fact]
    public async Task OrganizationFlowCoversHierarchyHeadcountMovementsLinkingProfileDocumentsAndCompleteness()
    {
        using var admin = await StartAsync();
        var today = Today();

        var departmentResponse = await admin.PostAsJsonAsync("/api/organization/departments", new
        {
            code = "OPS",
            name = "Operations",
            parentDepartmentId = OrganizationSeeder.HrDepartmentId,
            isActive = true,
            sortOrder = 3
        });
        departmentResponse.EnsureSuccessStatusCode();
        var department = (await departmentResponse.Content.ReadFromJsonAsync<DepartmentResponse>())!;
        Assert.Equal(OrganizationSeeder.HrDepartmentId, department.ParentDepartmentId);

        var positionResponse = await admin.PostAsJsonAsync("/api/organization/positions", new
        {
            code = "ANALYST",
            title = "Analyst",
            isActive = true
        });
        positionResponse.EnsureSuccessStatusCode();
        var position = (await positionResponse.Content.ReadFromJsonAsync<PositionResponse>())!;

        var assignmentResponse = await admin.PostAsJsonAsync("/api/organization/department-positions", new
        {
            departmentId = department.Id,
            positionId = position.Id,
            authorizedHeadcount = 1,
            isActive = true
        });
        assignmentResponse.EnsureSuccessStatusCode();

        var employee = await CreateEmployeeAsync(admin, "P12-EMP-01", department.Id, position.Id, "1992-03-04");
        Assert.Equal(new DateOnly(1992, 3, 4), employee.DateOfBirth);

        var assignments = (await admin.GetFromJsonAsync<EmployeeAssignmentResponse[]>(
            $"/api/organization/employees/{employee.Id}/assignments"))!;
        Assert.Single(assignments);
        Assert.True(assignments[0].IsCurrent);
        Assert.Equal(department.Id, assignments[0].DepartmentId);
        var history = (await admin.GetFromJsonAsync<EmployeeEmploymentHistoryResponse[]>(
            $"/api/organization/employees/{employee.Id}/employment-history"))!;
        Assert.Single(history);
        Assert.Equal(OrganizationSeeder.ActiveStatusId, history[0].NewStatusId);

        var blocked = await admin.PostAsJsonAsync("/api/organization/employees", new
        {
            employeeNumber = "P12-EMP-02",
            firstName = "Over",
            lastName = "Headcount",
            departmentId = department.Id,
            positionId = position.Id,
            employmentTypeId = OrganizationSeeder.PermanentTypeId,
            employmentStatusId = OrganizationSeeder.ActiveStatusId,
            originalHireDate = "2020-01-01",
            currentEmploymentStartDate = "2020-01-01"
        });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);

        var linkedUser = await CreateUserAsync(admin, "p12linked", employee.Id);
        Assert.Equal(employee.Id, linkedUser.EmployeeId);

        var movedResponse = await admin.PostAsJsonAsync($"/api/organization/employees/{employee.Id}/assignments", new
        {
            departmentId = OrganizationSeeder.HrDepartmentId,
            positionId = OrganizationSeeder.HrOfficerPositionId,
            employmentTypeId = OrganizationSeeder.PermanentTypeId,
            effectiveFrom = today,
            reason = "Moved to HR.",
            rowVersion = employee.RowVersion
        });
        movedResponse.EnsureSuccessStatusCode();
        var moved = (await movedResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.Equal(OrganizationSeeder.HrDepartmentId, moved.DepartmentId);
        var movedAssignments = (await admin.GetFromJsonAsync<EmployeeAssignmentResponse[]>(
            $"/api/organization/employees/{employee.Id}/assignments"))!;
        Assert.Equal(2, movedAssignments.Length);
        Assert.Single(movedAssignments, a => a.IsCurrent);
        Assert.Single(movedAssignments, a => !a.IsCurrent && a.EffectiveTo.HasValue);

        var statusResponse = await admin.PostAsJsonAsync($"/api/organization/employees/{employee.Id}/employment-history", new
        {
            employmentStatusId = OrganizationSeeder.OnLeaveStatusId,
            effectiveDate = today,
            reason = "Approved leave.",
            rowVersion = moved.RowVersion
        });
        statusResponse.EnsureSuccessStatusCode();
        var statusUpdated = (await statusResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        Assert.Equal("On Leave", statusUpdated.EmploymentStatusName);

        var terminalEmployee = await CreateEmployeeAsync(admin, "P12-EMP-03", OrganizationSeeder.HrDepartmentId,
            OrganizationSeeder.HrOfficerPositionId);
        var resignedResponse = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{terminalEmployee.Id}/employment-history", new
            {
                employmentStatusId = OrganizationSeeder.ResignedStatusId,
                effectiveDate = today,
                reason = "Resigned.",
                rowVersion = terminalEmployee.RowVersion
            });
        resignedResponse.EnsureSuccessStatusCode();
        var resigned = (await resignedResponse.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        var invalidTransition = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{terminalEmployee.Id}/employment-history", new
            {
                employmentStatusId = OrganizationSeeder.ActiveStatusId,
                effectiveDate = today,
                reason = "Invalid transition.",
                rowVersion = resigned.RowVersion
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalidTransition.StatusCode);

        (await admin.PutAsJsonAsync($"/api/organization/employees/{employee.Id}/personal-information", new
        {
            birthDate = "1992-03-04",
            birthPlace = "Cebu City",
            sexCode = "M",
            civilStatusCode = "S",
            citizenship = "PHL",
            bloodType = "O+"
        })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/organization/employees/{employee.Id}/contact-information", new
        {
            personalEmail = "p12.private@example.com",
            mobileNumber = "+63 917 000 0001",
            telephoneNumber = "(032) 000-0001"
        })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/organization/employees/{employee.Id}/addresses", new
        {
            addressType = "Residential",
            addressLine1 = "12 Mabini Street",
            city = "Cebu City",
            province = "Cebu",
            country = "Philippines"
        })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/organization/employees/{employee.Id}/emergency-contacts", new
        {
            fullName = "Jane Employee",
            relationship = "Spouse",
            contactNumber = "+63 917 000 0002"
        })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/organization/employees/{employee.Id}/government-identifications", new
        {
            idType = "SSS",
            number = "34-1234567-8"
        })).EnsureSuccessStatusCode();

        var profile = (await admin.GetFromJsonAsync<EmployeeProfileResponse>(
            $"/api/organization/employees/{employee.Id}/profile"))!;
        Assert.False(profile.IdentifiersMasked);
        Assert.Equal("Cebu City", profile.PersonalInformation!.BirthPlace);
        Assert.Equal("3412345678", profile.GovernmentIdentifications.Single().Number);
        Assert.Equal("Residential", profile.Addresses.Single().AddressType);
        Assert.Single(profile.EmergencyContacts);

        await UploadPdfAsync(admin, employee.Id, OrganizationSeeder.EmploymentContractTypeId, "contract.pdf");
        await UploadPdfAsync(admin, employee.Id, OrganizationSeeder.PersonalDataSheetTypeId, "pds.pdf");
        var documents = (await admin.GetFromJsonAsync<EmployeeDocumentResponse[]>(
            $"/api/organization/employees/{employee.Id}/documents"))!;
        Assert.Equal(2, documents.Length);

        var completeness = (await admin.GetFromJsonAsync<EmployeeCompletenessResponse>(
            $"/api/organization/employees/{employee.Id}/completeness"))!;
        Assert.True(completeness.PrivateAccess);
        Assert.True(completeness.HistoryAccess);
        Assert.True(completeness.DocumentsAccess);
        Assert.All(documents, document => Assert.Equal("Pending", document.VerificationStatus));
        Assert.Equal(78, completeness.Percentage);
        Assert.All(completeness.Sections.Where(section => section.Key != "documents"),
            section => Assert.True(section.IsComplete));
        var documentSection = completeness.Sections.Single(section => section.Key == "documents");
        Assert.False(documentSection.IsComplete);
        Assert.Contains("PendingVerification", string.Join(", ", documentSection.MissingItems));
        Assert.Equal(new[] { "personal", "employment", "documents" },
            completeness.Sections.Select(s => s.Key).ToArray());

        using var scope = Services.CreateScope();
        var orgDb = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        var auditEntries = await orgDb.AuditLogs.IgnoreQueryFilters().AsNoTracking().ToListAsync();
        Assert.Contains(auditEntries, a => a.Entity == "EmployeePersonalInformation" && a.Action == "Added");
        Assert.Contains(auditEntries, a => a.Entity == "EmployeeProfile" && a.Action == "Accessed");
        Assert.Contains(auditEntries, a => a.Entity == "EmployeeAssignment" && a.Action == "Added");
        Assert.DoesNotContain(auditEntries, a => a.Fields != null && a.Fields.Contains("34-1234567-8"));
        Assert.DoesNotContain(auditEntries, a => a.Fields != null && a.Fields.Contains("p12.private@example.com"));
    }

    [Fact]
    public async Task ListDirectoryAndWritesHonorDepartmentScopedPrivatePermission()
    {
        using var admin = await StartAsync();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        Guid Perm(string code) => permissions.Single(p => p.Code == code).Id;

        var hrEmployee = await CreateEmployeeAsync(admin, "P12-HR-01", OrganizationSeeder.HrDepartmentId,
            OrganizationSeeder.HrOfficerPositionId, "1991-02-03");
        var adminEmployee = await CreateEmployeeAsync(admin, "P12-ADMIN-01", OrganizationSeeder.AdminDepartmentId,
            OrganizationSeeder.HrOfficerPositionId, "1990-01-02");
        (await admin.PutAsJsonAsync($"/api/organization/employees/{adminEmployee.Id}/personal-information", new
        {
            birthDate = "1990-01-02",
            birthPlace = "Manila",
            sexCode = "M",
            civilStatusCode = "S",
            citizenship = "PHL"
        })).EnsureSuccessStatusCode();

        var user = await CreateUserAsync(admin, "p12scoped");
        var readRole = await CreateRoleAsync(admin, "P12Read", Perm("employees.read"));
        var privateRole = await CreateRoleAsync(admin, "P12Private", Perm("employees.private"));
        var manageRole = await CreateRoleAsync(admin, "P12Manage", Perm("employees.manage"));
        await AssignRolesAsync(admin, user,
            new { roleId = readRole.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } },
            new
            {
                roleId = privateRole.Id,
                scopes = new[] { new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId } }
            },
            new { roleId = manageRole.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } });

        using var scoped = CreateBrowserClient();
        await LoginAsync(scoped, "p12scoped", password);

        var list = (await scoped.GetFromJsonAsync<EmployeeResponse[]>("/api/organization/employees"))!;
        var listedHr = list.Single(e => e.Id == hrEmployee.Id);
        var listedAdmin = list.Single(e => e.Id == adminEmployee.Id);
        Assert.Equal(new DateOnly(1991, 2, 3), listedHr.DateOfBirth);
        Assert.Equal("M", listedHr.SexCode);
        Assert.Null(listedAdmin.DateOfBirth);
        Assert.Null(listedAdmin.SexCode);
        Assert.Null(listedAdmin.CivilStatusCode);
        Assert.Null(listedAdmin.NationalityCode);

        var directory = (await scoped.GetFromJsonAsync<EmployeePageResponse>(
            "/api/organization/employees/directory?pageSize=100"))!;
        var directoryHr = directory.Items.Single(e => e.Id == hrEmployee.Id);
        var directoryAdmin = directory.Items.Single(e => e.Id == adminEmployee.Id);
        Assert.Equal(new DateOnly(1991, 2, 3), directoryHr.DateOfBirth);
        Assert.Null(directoryAdmin.DateOfBirth);
        Assert.Null(directoryAdmin.SexCode);
        Assert.Null(directoryAdmin.CivilStatusCode);
        Assert.Null(directoryAdmin.NationalityCode);

        Assert.Equal(HttpStatusCode.OK,
            (await scoped.GetAsync($"/api/organization/employees/{hrEmployee.Id}/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await scoped.GetAsync($"/api/organization/employees/{adminEmployee.Id}/profile")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await scoped.PutAsJsonAsync(
            $"/api/organization/employees/{adminEmployee.Id}/contact-information",
            new { personalEmail = "blocked@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await scoped.PutAsJsonAsync(
            $"/api/organization/employees/{hrEmployee.Id}/contact-information",
            new { personalEmail = "allowed@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await scoped.PostAsJsonAsync(
            $"/api/organization/employees/{adminEmployee.Id}/archive",
            new { rowVersion = adminEmployee.RowVersion })).StatusCode);
    }
}
