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
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace HrisSys.ApiTests;

public sealed class CompanyBoundaryApiTests : WebApplicationFactory<Program>
{
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", new string('x', 48));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
            services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "org"));
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database + "identity"));
        });
    }
    private async Task<HttpClient> Start(bool group = true)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        using var scope = Services.CreateScope();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        var seed = new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService());
        await seed.SeedAsync(password);
        if (!group)
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var role = await identity.Roles.Include(r => r.Permissions)
                .SingleAsync(r => r.Id == Identity.Application.Services.AdministrationService.AdministratorRoleId);
            role.ReplacePermissions(role.Permissions.Where(p =>
                p.Code is not (CompanySecurity.GroupRead or CompanySecurity.GroupWrite)));
            await identity.SaveChangesAsync();
        }
        var login = await client.PostAsJsonAsync("/api/users/login", new { username = "administrator", password });
        login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken);
        Select(client, Company.DefaultId);
        return client;
    }
    private static void Select(HttpClient client, Guid company)
    {
        client.DefaultRequestHeaders.Remove("X-Company-Id");
        client.DefaultRequestHeaders.Add("X-Company-Id", company.ToString());
    }
    private static async Task<T> Post<T>(HttpClient client, string path, object body)
    {
        var result = await client.PostAsJsonAsync(path, body);
        Assert.True(result.IsSuccessStatusCode, await result.Content.ReadAsStringAsync());
        return (await result.Content.ReadFromJsonAsync<T>())!;
    }
    private static Task<CompanyResponse> CompanyB(HttpClient client) => Post<CompanyResponse>(client, "/api/companies",
        new { code = "B", legalName = "Company B", displayName = "B", country = "PH", currency = "PHP", timeZone = "Asia/Manila", isActive = true });

    private async Task<HttpClient> LoginAsync(string username, string password, Guid company)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        var login = await client.PostAsJsonAsync("/api/users/login", new { username, password });
        login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken);
        Select(client, company);
        return client;
    }

    private static async Task ReLoginAsync(HttpClient client, string username, string password)
    {
        var login = await client.PostAsJsonAsync("/api/users/login", new { username, password });
        login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken);
    }

    [Fact]
    public async Task CompanyScopedRolesDoNotTransferBetweenCompaniesAndRevocationsTakeEffect()
    {
        using var admin = await Start();
        var b = await CompanyB(admin);
        var memberPassword = Guid.NewGuid().ToString();
        var memberUser = await Post<UserResponse>(admin, "/api/users", new { username = "scoped.member", password = memberPassword });
        Select(admin, b.Id);
        var membership = await admin.PutAsJsonAsync($"/api/company-memberships/{memberUser.Id}?isService=false",
            new { isActive = true, employeeId = (Guid?)null });
        membership.EnsureSuccessStatusCode();
        var permissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var usersRead = permissions.Single(p => p.Code == "identity.users.read").Id;
        var rolesRead = permissions.Single(p => p.Code == "identity.roles.read").Id;

        Select(admin, Company.DefaultId);
        var defaultRole = await Post<RoleResponse>(admin, "/api/roles", new { name = "DefaultUsersReader" });
        (await admin.PutAsJsonAsync($"/api/roles/{defaultRole.Id}/permissions",
            new { ids = new[] { usersRead }, defaultRole.RowVersion })).EnsureSuccessStatusCode();
        Select(admin, b.Id);
        var betaRole = await Post<RoleResponse>(admin, "/api/roles", new { name = "BetaRolesReader" });
        (await admin.PutAsJsonAsync($"/api/roles/{betaRole.Id}/permissions",
            new { ids = new[] { rolesRead }, betaRole.RowVersion })).EnsureSuccessStatusCode();

        Select(admin, Company.DefaultId);
        var defaultUser = (await admin.GetFromJsonAsync<UserResponse>($"/api/users/{memberUser.Id}"))!;
        (await admin.PutAsJsonAsync($"/api/users/{memberUser.Id}/roles", new
        {
            assignments = new[] { new { roleId = defaultRole.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } } },
            defaultUser.RowVersion
        })).EnsureSuccessStatusCode();
        Select(admin, b.Id);
        var betaUser = (await admin.GetFromJsonAsync<UserResponse>($"/api/users/{memberUser.Id}"))!;
        (await admin.PutAsJsonAsync($"/api/users/{memberUser.Id}/roles", new
        {
            assignments = new[] { new { roleId = betaRole.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } } },
            betaUser.RowVersion
        })).EnsureSuccessStatusCode();

        using var member = await LoginAsync("scoped.member", memberPassword, b.Id);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/users")).StatusCode);
        var betaProfile = (await member.GetFromJsonAsync<Profile>("/api/users/me"))!;
        Assert.Contains("identity.roles.read", betaProfile.Permissions);
        Assert.DoesNotContain("identity.users.read", betaProfile.Permissions);

        Select(member, Company.DefaultId);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/roles")).StatusCode);
        var defaultProfile = (await member.GetFromJsonAsync<Profile>("/api/users/me"))!;
        Assert.Contains("identity.users.read", defaultProfile.Permissions);
        Assert.DoesNotContain("identity.roles.read", defaultProfile.Permissions);

        // Changing a role permission invalidates the existing session and requires a fresh sign-in.
        Select(admin, Company.DefaultId);
        var currentRole = (await admin.GetFromJsonAsync<RoleResponse[]>("/api/roles"))!.Single(r => r.Id == defaultRole.Id);
        (await admin.PutAsJsonAsync($"/api/roles/{defaultRole.Id}/permissions",
            new { ids = Array.Empty<Guid>(), currentRole.RowVersion })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/users")).StatusCode);
        await ReLoginAsync(member, "scoped.member", memberPassword);
        Select(member, Company.DefaultId);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/users")).StatusCode);

        // Deactivating membership revokes company access on the next request without a new token.
        Select(member, b.Id);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/roles")).StatusCode);
        Select(admin, b.Id);
        var revoke = await admin.PutAsJsonAsync($"/api/company-memberships/{memberUser.Id}?isService=false",
            new { isActive = false, employeeId = (Guid?)null });
        revoke.EnsureSuccessStatusCode();
        Select(member, b.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/roles")).StatusCode);
        var remainingCompanies = (await member.GetFromJsonAsync<CompanyResponse[]>("/api/companies/available"))!;
        Assert.DoesNotContain(remainingCompanies, company => company.Id == b.Id);
        Assert.Contains(remainingCompanies, company => company.Id == Company.DefaultId);
    }

    [Fact]
    public async Task CompanyManagementEnforcesUniqueCodesAndBlocksDeletingReferencedCompanies()
    {
        using var client = await Start();
        var b = await CompanyB(client);
        var duplicate = await client.PostAsJsonAsync("/api/companies", new
        {
            code = "b", legalName = "Duplicate B", displayName = "Duplicate B", country = "PH", currency = "PHP",
            timeZone = "Asia/Manila", isActive = true
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var c = await Post<CompanyResponse>(client, "/api/companies", new
        {
            code = "C", legalName = "Company C", displayName = "C", country = "PH", currency = "PHP",
            timeZone = "Asia/Manila", isActive = true
        });
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/companies/{c.Id}")).StatusCode);

        Select(client, b.Id);
        await Post<DepartmentResponse>(client, "/api/organization/departments", new { code = "OPS", name = "Operations", isActive = true });
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/companies/{b.Id}")).StatusCode);
        var status = await client.PutAsJsonAsync($"/api/companies/{b.Id}/status", new { isActive = false, b.RowVersion });
        status.EnsureSuccessStatusCode();
        Assert.DoesNotContain((await client.GetFromJsonAsync<CompanyResponse[]>("/api/companies/available"))!, company => company.Id == b.Id);
    }

    [Fact]
    public async Task LegacyAdminIsDefaultOnlyAndMissingInactiveOrRevokedCompanyDeniesAccess()
    {
        using var client = await Start(false);
        Assert.Single((await client.GetFromJsonAsync<CompanyResponse[]>("/api/companies/available"))!);
        client.DefaultRequestHeaders.Remove("X-Company-Id");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/organization/departments")).StatusCode);
        Select(client, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/organization/employees")).StatusCode);
        Select(client, Company.DefaultId);
        using var scope = Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var membership = await identity.CompanyMemberships.SingleAsync();
        membership.IsActive = false;
        await identity.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/organization/departments")).StatusCode);
        membership.IsActive = true;
        await identity.SaveChangesAsync();
        var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        using (org.BeginSetupScope())
        {
            (await org.Companies.SingleAsync()).IsActive = false;
            await org.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/organization/departments")).StatusCode);
    }

    [Fact]
    public async Task TwoCompaniesDenyForeignProfilesWritesDocumentsHistoryAndReferences()
    {
        using var client = await Start();
        var b = await CompanyB(client);
        var source = OrganizationSeeder.DefaultEmployeeId;
        var documentId = Guid.NewGuid();
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            using var setup = db.BeginSetupScope();
            db.EmployeeDocuments.Add(new EmployeeDocument { Id = documentId, CompanyId = Company.DefaultId,
                EmployeeId = source, DocumentTypeId = OrganizationSeeder.PersonalDataSheetTypeId,
                OriginalFileName = "private.pdf", StorageKey = "private-test", ContentType = "application/pdf", FileSize = 20 });
            await db.SaveChangesAsync();
        }
        Select(client, b.Id);
        Assert.Empty((await client.GetFromJsonAsync<EmployeeResponse[]>("/api/organization/employees"))!);
        foreach (var suffix in new[] { "", "/profile", "/assignments", "/employment-history", "/documents", $"/documents/{documentId}/download" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/organization/employees/{source}{suffix}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/organization/employees/{source}/contact-information", new { mobileNumber = "123" })).StatusCode);
        var existingCode = "HR";
        var created = await Post<DepartmentResponse>(client, "/api/organization/departments", new { code = existingCode, name = "B HR", isActive = true });
        Assert.Equal(existingCode, created.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/organization/departments", new { code = existingCode, name = "Duplicate", isActive = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/organization/department-positions",
            new { departmentId = created.Id, positionId = OrganizationSeeder.HrOfficerPositionId, isActive = true })).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentEmploymentAndTransferRetainPersonAndCompanyHistory(bool concurrent)
    {
        using var client = await Start();
        var b = await CompanyB(client);
        var source = await Post<EmployeeResponse>(client, "/api/organization/employees", new {
            employeeNumber = "TRANSFER", firstName = "Test", lastName = "Person", departmentId = OrganizationSeeder.HrDepartmentId,
            positionId = OrganizationSeeder.HrOfficerPositionId, employmentTypeId = OrganizationSeeder.PermanentTypeId,
            employmentStatusId = OrganizationSeeder.ActiveStatusId, originalHireDate = "2020-01-01", currentEmploymentStartDate = "2020-01-01" });
        Select(client, b.Id);
        var department = await Post<DepartmentResponse>(client, "/api/organization/departments", new { code = "HR", name = "B HR", isActive = true });
        var position = await Post<PositionResponse>(client, "/api/organization/positions", new { code = "STAFF", title = "Staff", isActive = true });
        await Post<DepartmentPositionResponse>(client, "/api/organization/department-positions", new { departmentId = department.Id, positionId = position.Id, isActive = true });
        var type = await Post<EmploymentTypeResponse>(client, "/api/organization/employment-types", new { code = "REG", name = "Regular", isActive = true });
        var status = await Post<EmploymentStatusResponse>(client, "/api/organization/employment-statuses", new { code = "ACTIVE", name = "Active", isActive = true, allowsAccess = true });
        Select(client, Company.DefaultId);
        var additional = new { departmentId = OrganizationSeeder.AdminDepartmentId, positionId = OrganizationSeeder.ManagerPositionId,
            employmentTypeId = OrganizationSeeder.PermanentTypeId, effectiveFrom = "2021-01-01", reason = "Secondary role", rowVersion = source.RowVersion };
        await Post<Guid>(client, $"/api/organization/employees/{source.Id}/additional-assignments", additional);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/organization/employees/{source.Id}/additional-assignments", additional)).StatusCode);
        var request = new { targetCompanyId = b.Id, employeeNumber = "B-01", departmentId = department.Id, positionId = position.Id,
            employmentTypeId = type.Id, employmentStatusId = status.Id, effectiveFrom = "2024-01-01", sourceEndStatusId = OrganizationSeeder.SeparatedStatusId,
            reason = "Transfer", rowVersion = source.RowVersion };
        var operation = concurrent ? "concurrent-employments" : "transfer";
        var moved = await Post<CompanyEmploymentResponse>(client, $"/api/organization/employees/{source.Id}/{operation}", request);
        Assert.Equal(source.PersonId, moved.PersonId);
        var ended = (await client.GetFromJsonAsync<EmployeeResponse>($"/api/organization/employees/{source.Id}"))!;
        Assert.Equal(concurrent ? null : new DateOnly(2023, 12, 31), ended.SeparationDate);
        var assignments = (await client.GetFromJsonAsync<EmployeeAssignmentResponse[]>($"/api/organization/employees/{source.Id}/assignments"))!;
        Assert.Contains(assignments, a => !a.IsPrimary);
        if (!concurrent) Assert.All(assignments, a => Assert.NotNull(a.EffectiveTo));
        Select(client, b.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/organization/employees/{source.Id}/employment-history")).StatusCode);
        Assert.Equal(moved.EmployeeId, (await client.GetFromJsonAsync<EmployeeResponse>($"/api/organization/employees/{moved.EmployeeId}"))!.Id);
    }
}
