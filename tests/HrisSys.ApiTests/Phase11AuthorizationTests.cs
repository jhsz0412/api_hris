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

public sealed class Phase11AuthorizationTests : WebApplicationFactory<Program>
{
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();
    private readonly string storageRoot = Path.Combine(Path.GetTempPath(), "hrissys-p11-" + Guid.NewGuid().ToString("N"));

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
        Guid departmentId, Guid? reportsTo = null)
    {
        var response = await admin.PostAsJsonAsync("/api/organization/employees", new
        {
            employeeNumber = number,
            firstName = "Emp",
            lastName = number,
            dateOfBirth = "1992-03-04",
            sexCode = "M",
            departmentId,
            positionId = OrganizationSeeder.HrOfficerPositionId,
            reportsToEmployeeId = reportsTo,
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

    private static async Task AssignRoleAsync(HttpClient admin, UserResponse user, Guid roleId, params object[] scopes)
    {
        var response = await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles", new
        {
            assignments = new[] { new { roleId, scopes } },
            rowVersion = user.RowVersion
        });
        response.EnsureSuccessStatusCode();
    }

    private static async Task<EmployeeDocumentResponse> UploadPdfAsync(HttpClient admin, Guid employeeId, Guid docTypeId)
    {
        using var form = new MultipartFormDataContent();
        var bytes = "%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF\n"u8.ToArray();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(fileContent, "file", "clearance.pdf");
        form.Add(new StringContent(docTypeId.ToString()), "documentTypeId");
        var response = await admin.PostAsync($"/api/organization/employees/{employeeId}/documents", form);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EmployeeDocumentResponse>())!;
    }

    [Fact]
    public async Task EnforcesRoleSeparationScopesMaskingIdorAndAuditLogging()
    {
        using var admin = await StartAsync();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        Guid Perm(string code) => permissions.Single(p => p.Code == code).Id;

        var hrHead = await CreateEmployeeAsync(admin, "P11-HR-HEAD", OrganizationSeeder.HrDepartmentId);
        var hrStaff = await CreateEmployeeAsync(admin, "P11-HR-STAFF", OrganizationSeeder.HrDepartmentId, reportsTo: hrHead.Id);
        var adminEmp = await CreateEmployeeAsync(admin, "P11-ADMIN-01", OrganizationSeeder.AdminDepartmentId);

        // Seed government ID + document type + document for both HR staff and Admin employee.
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/organization/employees/{hrStaff.Id}/government-identifications",
            new { idType = "SSS", number = "34-1234567-8" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync(
            $"/api/organization/employees/{adminEmp.Id}/government-identifications",
            new { idType = "SSS", number = "99-8765432-1" })).StatusCode);

        var docTypeRes = await admin.PostAsJsonAsync("/api/organization/document-types", new
        {
            code = "NBI",
            name = "NBI Clearance",
            isRequired = true,
            isActive = true,
            sortOrder = 1
        });
        docTypeRes.EnsureSuccessStatusCode();
        var docType = (await docTypeRes.Content.ReadFromJsonAsync<EmployeeDocumentTypeResponse>())!;
        var hrDoc = await UploadPdfAsync(admin, hrStaff.Id, docType.Id);
        var adminDoc = await UploadPdfAsync(admin, adminEmp.Id, docType.Id);

        // 1. Directory-only employee (Other Employee): employees.read only -> no 201 profile, history, or documents.
        var dirUser = await CreateUserAsync(admin, "p11dir", adminEmp.Id);
        var dirRole = await CreateRoleAsync(admin, "DirectoryOnly", Perm("employees.read"));
        await AssignRoleAsync(admin, dirUser, dirRole.Id, new { scopeType = ScopeType.Organization });
        using var dirClient = CreateBrowserClient();
        await LoginAsync(dirClient, "p11dir", password);

        var dirMaster = (await dirClient.GetFromJsonAsync<EmployeeResponse>($"/api/organization/employees/{hrStaff.Id}"))!;
        Assert.Null(dirMaster.DateOfBirth);
        Assert.Equal(HttpStatusCode.Forbidden, (await dirClient.GetAsync($"/api/organization/employees/{hrStaff.Id}/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dirClient.GetAsync($"/api/organization/employees/{hrStaff.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dirClient.GetAsync($"/api/organization/employees/{hrStaff.Id}/employment-history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dirClient.GetAsync($"/api/organization/employees/{hrStaff.Id}/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dirClient.GetAsync(
            $"/api/organization/employees/{hrStaff.Id}/documents/{hrDoc.Id}/versions/{hrDoc.CurrentVersionId}/content")).StatusCode);

        var dirComp = (await dirClient.GetFromJsonAsync<EmployeeCompletenessResponse>($"/api/organization/employees/{hrStaff.Id}/completeness"))!;
        Assert.False(dirComp.PrivateAccess);
        Assert.False(dirComp.HistoryAccess);
        Assert.False(dirComp.DocumentsAccess);
        Assert.Single(dirComp.Sections);

        // 2. Employee (Own scope): can read own profile/history/docs/IDs; IDOR on another employee is blocked.
        var selfUser = await CreateUserAsync(admin, "p11self", hrStaff.Id);
        var selfRole = await CreateRoleAsync(admin, "EmployeeSelf",
            Perm("employees.read"), Perm("employees.private"), Perm("employees.history.read"),
            Perm("employees.documents.read"), Perm("employees.identifiers.read"));
        await AssignRoleAsync(admin, selfUser, selfRole.Id, new { scopeType = ScopeType.Own });
        using var selfClient = CreateBrowserClient();
        await LoginAsync(selfClient, "p11self", password);

        var ownProfile = (await selfClient.GetFromJsonAsync<EmployeeProfileResponse>($"/api/organization/employees/{hrStaff.Id}/profile"))!;
        Assert.False(ownProfile.IdentifiersMasked);
        Assert.Equal("3412345678", Assert.Single(ownProfile.GovernmentIdentifications).Number);
        Assert.Equal(HttpStatusCode.OK, (await selfClient.GetAsync(
            $"/api/organization/employees/{hrStaff.Id}/documents/{hrDoc.Id}/versions/{hrDoc.CurrentVersionId}/content")).StatusCode);

        // IDOR attempts against adminEmp must return 404.
        Assert.Equal(HttpStatusCode.NotFound, (await selfClient.GetAsync($"/api/organization/employees/{adminEmp.Id}/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await selfClient.GetAsync($"/api/organization/employees/{adminEmp.Id}/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await selfClient.GetAsync($"/api/organization/employees/{adminEmp.Id}/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await selfClient.GetAsync(
            $"/api/organization/employees/{adminEmp.Id}/documents/{adminDoc.Id}/versions/{adminDoc.CurrentVersionId}/content")).StatusCode);

        // 3. Department Head: Organization directory + Department-scoped private/history/documents (without identifiers.read -> masked!).
        var deptHeadUser = await CreateUserAsync(admin, "p11depthead", hrHead.Id);
        var deptDirRole = await CreateRoleAsync(admin, "DeptHeadDir", Perm("employees.read"));
        var deptPrivRole = await CreateRoleAsync(admin, "DeptHeadPriv",
            Perm("employees.private"), Perm("employees.history.read"), Perm("employees.documents.read"));
        var deptAssignRes = await admin.PutAsJsonAsync($"/api/users/{deptHeadUser.Id}/roles", new
        {
            assignments = new object[]
            {
                new { roleId = deptDirRole.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } },
                new { roleId = deptPrivRole.Id, scopes = new[] { new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId } } }
            },
            rowVersion = deptHeadUser.RowVersion
        });
        deptAssignRes.EnsureSuccessStatusCode();
        using var deptClient = CreateBrowserClient();
        await LoginAsync(deptClient, "p11depthead", password);

        // Can read HR staff (same department) with masked government IDs.
        var deptProfile = (await deptClient.GetFromJsonAsync<EmployeeProfileResponse>($"/api/organization/employees/{hrStaff.Id}/profile"))!;
        Assert.True(deptProfile.IdentifiersMasked);
        Assert.True(Assert.Single(deptProfile.GovernmentIdentifications).IsMasked);
        Assert.NotEqual("3412345678", Assert.Single(deptProfile.GovernmentIdentifications).Number);

        // Cross-department access to adminEmp is blocked for confidential endpoints, while directory master masks private fields.
        var crossMaster = (await deptClient.GetFromJsonAsync<EmployeeResponse>($"/api/organization/employees/{adminEmp.Id}"))!;
        Assert.Null(crossMaster.DateOfBirth);
        var crossComp = (await deptClient.GetFromJsonAsync<EmployeeCompletenessResponse>($"/api/organization/employees/{adminEmp.Id}/completeness"))!;
        Assert.False(crossComp.PrivateAccess);
        Assert.False(crossComp.HistoryAccess);
        Assert.False(crossComp.DocumentsAccess);
        Assert.Equal(HttpStatusCode.NotFound, (await deptClient.GetAsync($"/api/organization/employees/{adminEmp.Id}/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await deptClient.GetAsync($"/api/organization/employees/{adminEmp.Id}/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await deptClient.GetAsync(
            $"/api/organization/employees/{adminEmp.Id}/documents/{adminDoc.Id}/versions/{adminDoc.CurrentVersionId}/content")).StatusCode);

        // 4. Privilege escalation check: scoped write grants do not allow writes.
        var escUser = await CreateUserAsync(admin, "p11esc");
        var escRole = await CreateRoleAsync(admin, "ScopedWriter",
            Perm("employees.read"), Perm("employees.manage"), Perm("employees.documents.manage"));
        await AssignRoleAsync(admin, escUser, escRole.Id,
            new { scopeType = ScopeType.Department, departmentId = OrganizationSeeder.HrDepartmentId });
        using var escClient = CreateBrowserClient();
        await LoginAsync(escClient, "p11esc", password);
        Assert.Equal(HttpStatusCode.Forbidden, (await escClient.PutAsJsonAsync(
            $"/api/organization/employees/{hrStaff.Id}/contact-information",
            new { mobileNumber = "+639170001111" })).StatusCode);

        // 5. Audit logging check: confidential access & modifications are recorded without leaking HR values.
        using var scope = Services.CreateScope();
        var orgDb = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        var auditEntries = await orgDb.AuditLogs.IgnoreQueryFilters().AsNoTracking().ToListAsync();
        Assert.Contains(auditEntries, a => a.Entity == "EmployeeProfile" && a.Action == "Accessed" && a.RecordKey == hrStaff.Id.ToString());
        Assert.Contains(auditEntries, a => a.Entity == "EmployeeDocumentContent" && a.Action == "Accessed" && a.RecordKey.Contains(hrDoc.Id.ToString()));
        Assert.DoesNotContain(auditEntries, a => a.Fields != null && a.Fields.Contains("34-1234567-8"));
    }
}
