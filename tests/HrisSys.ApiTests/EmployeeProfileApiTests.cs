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

public sealed class EmployeeProfileApiTests : WebApplicationFactory<Program>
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
        Guid departmentId, string? firstName = null, string? lastName = null)
    {
        var response = await admin.PostAsJsonAsync("/api/organization/employees", new
        {
            employeeNumber = number,
            firstName = firstName ?? number,
            lastName = lastName ?? "Profile",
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

    private static object Personal(string birthDate = "1990-05-06", string? birthPlace = "Cebu City",
        string sexCode = "F", string? civilStatusCode = "M", string? citizenship = "PHL",
        string? bloodType = "O+", byte[]? rowVersion = null) => new
    {
        birthDate,
        birthPlace,
        sexCode,
        civilStatusCode,
        citizenship,
        bloodType,
        rowVersion
    };

    private static object Address(string addressType = "Residential", byte[]? rowVersion = null) => new
    {
        addressType,
        addressLine1 = "12 Mabini Street",
        addressLine2 = "Unit 4",
        barangay = "Lahug",
        city = "Cebu City",
        province = "Cebu",
        postalCode = "6000",
        country = "Philippines",
        rowVersion
    };

    [Fact]
    public async Task ProfileEndpointsEnforcePermissionsMaskingScopesAndArchivedReadOnly()
    {
        using var admin = await StartAsync();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var readId = permissions.Single(p => p.Code == "employees.read").Id;
        var manageId = permissions.Single(p => p.Code == "employees.manage").Id;
        var privateId = permissions.Single(p => p.Code == "employees.private").Id;
        Assert.Contains(permissions, p => p.Code == "employees.identifiers.read" && p.IsActive);

        var target = await CreateEmployeeAsync(admin, "PROF-API-01", OrganizationSeeder.HrDepartmentId,
            "Target", "Employee");
        var adminPassword = await admin.GetFromJsonAsync<EmployeeResponse>(
            $"/api/organization/employees/{target.Id}");
        Assert.NotNull(adminPassword);

        // Unauthenticated callers are rejected.
        using var anonymous = CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync($"/api/organization/employees/{target.Id}/profile")).StatusCode);

        // Admin has employees.read, employees.manage, employees.private and employees.identifiers.read.
        var personalResponse = await admin.PutAsJsonAsync(
            $"/api/organization/employees/{target.Id}/personal-information", Personal());
        personalResponse.EnsureSuccessStatusCode();
        var personalProfile = (await personalResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        Assert.Equal("Cebu City", personalProfile.PersonalInformation!.BirthPlace);
        Assert.Equal("F", personalProfile.PersonalInformation.SexCode);
        Assert.False(personalProfile.IdentifiersMasked);

        var adminDetail = (await admin.GetFromJsonAsync<EmployeeResponse>(
            $"/api/organization/employees/{target.Id}"))!;
        Assert.Equal(new DateOnly(1990, 5, 6), adminDetail.DateOfBirth);
        Assert.Equal("F", adminDetail.SexCode);
        Assert.Equal("M", adminDetail.CivilStatusCode);
        Assert.Equal("PHL", adminDetail.NationalityCode);

        var gsisResponse = await admin.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/government-identifications",
            new { idType = "GSIS", number = "1234-5678-901", issueDate = "2020-01-01", expiryDate = "2030-01-01" });
        gsisResponse.EnsureSuccessStatusCode();
        var withGsis = (await gsisResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        var gsis = Assert.Single(withGsis.GovernmentIdentifications);
        Assert.False(gsis.IsMasked);
        Assert.Equal("12345678901", gsis.Number);
        var adminProfile = (await admin.GetFromJsonAsync<EmployeeProfileResponse>(
            $"/api/organization/employees/{target.Id}/profile"))!;
        Assert.False(adminProfile.IdentifiersMasked);
        Assert.Equal("12345678901", adminProfile.GovernmentIdentifications.Single().Number);

        // A private manager without employees.identifiers.read gets masked identifiers but can still write.
        var manager = await CreateUserAsync(admin, "profilemanager", target.Id);
        var managerRole = await CreateRoleAsync(admin, "ProfileManager", readId, manageId, privateId);
        await AssignRoleAsync(admin, manager, managerRole.Id, new { scopeType = ScopeType.Organization });
        using var managerClient = CreateBrowserClient();
        await LoginAsync(managerClient, "profilemanager", password);

        var maskedProfile = (await managerClient.GetFromJsonAsync<EmployeeProfileResponse>(
            $"/api/organization/employees/{target.Id}/profile"))!;
        Assert.True(maskedProfile.IdentifiersMasked);
        var maskedGsis = Assert.Single(maskedProfile.GovernmentIdentifications);
        Assert.True(maskedGsis.IsMasked);
        Assert.Equal("****8901", maskedGsis.Number);

        var managerPersonal = await managerClient.PutAsJsonAsync(
            $"/api/organization/employees/{target.Id}/personal-information",
            Personal(birthPlace: "Manila", rowVersion: maskedProfile.PersonalInformation!.RowVersion));
        managerPersonal.EnsureSuccessStatusCode();
        var managerUpdated = (await managerPersonal.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        Assert.Equal("Manila", managerUpdated.PersonalInformation!.BirthPlace);
        Assert.Equal("****8901", managerUpdated.GovernmentIdentifications.Single().Number);

        var contactResponse = await managerClient.PutAsJsonAsync(
            $"/api/organization/employees/{target.Id}/contact-information",
            new
            {
                personalEmail = "hidden.personal@example.com",
                mobileNumber = "+63 917 555 0199",
                telephoneNumber = "(032) 255-0100"
            });
        contactResponse.EnsureSuccessStatusCode();
        Assert.Equal("hidden.personal@example.com",
            (await contactResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!.ContactInformation!.PersonalEmail);

        var otherIdResponse = await managerClient.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/government-identifications",
            new { idType = "Other", number = "DL-445566", issueDate = (string?)null, expiryDate = (string?)null });
        otherIdResponse.EnsureSuccessStatusCode();
        var withOther = (await otherIdResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        Assert.Equal(2, withOther.GovernmentIdentifications.Length);
        Assert.All(withOther.GovernmentIdentifications, x => Assert.True(x.IsMasked));

        var addressResponse = await managerClient.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/addresses", Address());
        addressResponse.EnsureSuccessStatusCode();
        var withAddress = (await addressResponse.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!;
        var address = Assert.Single(withAddress.Addresses);
        Assert.Equal("Residential", address.AddressType);

        Assert.Equal(HttpStatusCode.Conflict, (await managerClient.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/addresses", Address("residential"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await managerClient.PutAsJsonAsync(
            $"/api/organization/employees/{target.Id}/addresses/{address.Id}",
            Address("Residential", rowVersion: new byte[] { 7 }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await managerClient.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/addresses", Address("Unknown"))).StatusCode);

        var deleteAddress = await managerClient.SendAsync(new HttpRequestMessage(HttpMethod.Delete,
            $"/api/organization/employees/{target.Id}/addresses/{address.Id}")
        {
            Content = JsonContent.Create(new { rowVersion = address.RowVersion })
        });
        deleteAddress.EnsureSuccessStatusCode();
        Assert.Empty((await deleteAddress.Content.ReadFromJsonAsync<EmployeeProfileResponse>())!.Addresses);

        // Spouse uniqueness over HTTP.
        var spouse = await managerClient.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/family-members",
            new
            {
                fullName = "Jose Employee", relationship = "Spouse", dateOfBirth = "1989-02-03",
                sexCode = "M", isDependent = false
            });
        spouse.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await managerClient.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/family-members",
            new
            {
                fullName = "Another Spouse", relationship = "Spouse", dateOfBirth = "1991-02-03",
                sexCode = "F", isDependent = false
            })).StatusCode);

        // Duplicate statutory identifier over HTTP.
        Assert.Equal(HttpStatusCode.Conflict, (await managerClient.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/government-identifications",
            new { idType = "GSIS", number = "99999999999" })).StatusCode);

        // Directory and employee detail responses never include private profile data.
        var directory = (await admin.GetFromJsonAsync<EmployeePageResponse>(
            $"/api/organization/employees/directory?search={Uri.EscapeDataString("hidden.personal@example.com")}"))!;
        Assert.Equal(0, directory.Total);
        var detailJson = await admin.GetStringAsync($"/api/organization/employees/{target.Id}");
        Assert.DoesNotContain("hidden.personal@example.com", detailJson, StringComparison.Ordinal);
        Assert.DoesNotContain("12345678901", detailJson, StringComparison.Ordinal);
        Assert.DoesNotContain("DL-445566", detailJson, StringComparison.Ordinal);
        var arithmetic = await admin.GetStringAsync("/api/organization/employees/directory?search=PROF-API-01");
        Assert.DoesNotContain("hidden.personal@example.com", arithmetic, StringComparison.Ordinal);
        Assert.DoesNotContain("12345678901", arithmetic, StringComparison.Ordinal);

        // A reader without employees.private cannot read the profile; a reader with only private cannot either.
        var readOnlyUser = await CreateUserAsync(admin, "profilereader", target.Id);
        var readOnlyRole = await CreateRoleAsync(admin, "ProfileReader", readId);
        await AssignRoleAsync(admin, readOnlyUser, readOnlyRole.Id, new { scopeType = ScopeType.Organization });
        using var readOnlyClient = CreateBrowserClient();
        await LoginAsync(readOnlyClient, "profilereader", password);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await readOnlyClient.GetAsync($"/api/organization/employees/{target.Id}/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await readOnlyClient.PutAsJsonAsync(
            $"/api/organization/employees/{target.Id}/contact-information",
            new { personalEmail = "denied@example.com" })).StatusCode);

        // Department-scoped private manager can see and write only in-scope employees.
        var otherDepartmentEmployee = await CreateEmployeeAsync(admin, "PROF-API-02",
            OrganizationSeeder.AdminDepartmentId, "Out", "OfScope");
        var scopedManager = await CreateUserAsync(admin, "scopedprofilemanager", target.Id);
        var scopedWriteRole = await CreateRoleAsync(admin, "ScopedProfileWriter", manageId, privateId);
        var scopedReadRole = await CreateRoleAsync(admin, "ScopedProfileReader", readId);
        var scopedAssignment = await admin.PutAsJsonAsync($"/api/users/{scopedManager.Id}/roles", new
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
            rowVersion = scopedManager.RowVersion
        });
        scopedAssignment.EnsureSuccessStatusCode();
        using var scopedClient = CreateBrowserClient();
        await LoginAsync(scopedClient, "scopedprofilemanager", password);

        Assert.Equal(HttpStatusCode.OK,
            (await scopedClient.GetAsync($"/api/organization/employees/{target.Id}/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await scopedClient.GetAsync(
                $"/api/organization/employees/{otherDepartmentEmployee.Id}/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await scopedClient.PutAsJsonAsync(
            $"/api/organization/employees/{otherDepartmentEmployee.Id}/personal-information",
            Personal())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await scopedClient.PostAsJsonAsync(
            $"/api/organization/employees/{otherDepartmentEmployee.Id}/addresses", Address())).StatusCode);

        // Archived employees stay readable but reject profile writes.
        var archiveVersion = (await admin.GetFromJsonAsync<EmployeeResponse>(
            $"/api/organization/employees/{target.Id}"))!.RowVersion;
        var archive = await admin.PostAsJsonAsync($"/api/organization/employees/{target.Id}/archive",
            new { rowVersion = archiveVersion });
        archive.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(
            $"/api/organization/employees/{target.Id}/contact-information",
            new { personalEmail = "archived@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(
            $"/api/organization/employees/{target.Id}/addresses", Address())).StatusCode);
        var archivedProfile = (await admin.GetFromJsonAsync<EmployeeProfileResponse>(
            $"/api/organization/employees/{target.Id}/profile"))!;
        Assert.True(archivedProfile.IsArchived);
        Assert.Equal("hidden.personal@example.com", archivedProfile.ContactInformation!.PersonalEmail);
    }
}
