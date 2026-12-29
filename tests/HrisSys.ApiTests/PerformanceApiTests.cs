using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Approvals.Infrastructure.Persistence;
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
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Performance.Application;
using Performance.Infrastructure;

namespace HrisSys.ApiTests;

public sealed class PerformanceApiTests : WebApplicationFactory<Program>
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
            services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database + "-identity"));
            services.RemoveAll<IDbContextOptionsConfiguration<ApprovalsDbContext>>();
            services.AddDbContext<ApprovalsDbContext>(o => o.UseInMemoryDatabase(database + "-approvals"));
            services.RemoveAll<IDbContextOptionsConfiguration<PerformanceDbContext>>();
            services.AddDbContext<PerformanceDbContext>(o => o.UseInMemoryDatabase(database + "-performance"));
        });
    }

    private HttpClient BrowserClient(Guid? companyId = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        client.DefaultRequestHeaders.Add("X-Company-Id", (companyId ?? Company.DefaultId).ToString());
        return client;
    }

    private async Task<HttpClient> StartAdminAsync()
    {
        using var scope = Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await new IdentitySeeder(identity, new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService()).GrantGroupAdministratorAsync();
        var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        await OrganizationTestSeeder.SeedAsync(org);
        var performance = scope.ServiceProvider.GetRequiredService<PerformanceDbContext>();
        await new PerformanceSeeder(performance).SeedAsync([Company.DefaultId]);
        var client = BrowserClient();
        await LoginAsync(client, "administrator", password);
        return client;
    }

    private async Task LoginAsync(HttpClient client, string username, string? secret = null)
    {
        var response = await client.PostAsJsonAsync("/api/users/login", new { username, password = secret ?? password });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
    }

    private async Task<HttpClient> CreateScopedUserAsync(
        HttpClient admin,
        string username,
        Guid? employeeId,
        ScopeType scopeType,
        params string[] permissionCodes)
    {
        var user = (await (await admin.PostAsJsonAsync("/api/users", new
        {
            username,
            password,
            employeeId
        })).Content.ReadFromJsonAsync<UserResponse>())!;
        var role = (await (await admin.PostAsJsonAsync("/api/roles", new { name = username + "-role" }))
            .Content.ReadFromJsonAsync<RoleResponse>())!;
        var allPermissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var ids = allPermissions.Where(p => permissionCodes.Contains(p.Code)).Select(p => p.Id).ToArray();
        Assert.Equal(permissionCodes.Length, ids.Length);

        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions",
            new { ids, role.RowVersion })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles", new
        {
            assignments = new[]
            {
                new { roleId = role.Id, scopes = new[] { new { scopeType, companyId = Company.DefaultId } } }
            },
            user.RowVersion
        })).EnsureSuccessStatusCode();

        var client = BrowserClient();
        await LoginAsync(client, username);
        return client;
    }

    [Fact]
    public async Task PerformanceEndpointsEnforceAuthenticationRbacScopesAndSingleCompanyIsolation()
    {
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/performance/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/performance/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/performance/mine/plans")).StatusCode);

        using var admin = await StartAdminAsync();

        // Seed a second company in Organization to verify cross-company and multi-company header isolation
        var secondCompanyId = Guid.NewGuid();
        await using (var scope = Services.CreateAsyncScope())
        {
            var org = scope.ServiceProvider.GetRequiredService<OrganizationDbContext>();
            using var setup = org.BeginSetupScope();
            var otherCompany = new Company
            {
                Id = secondCompanyId,
                Code = "OTHER",
                LegalName = "Other Company",
                DisplayName = "Other Company",
                TimeZone = "Asia/Manila",
                IsActive = true
            };
            otherCompany.Validate();
            org.Companies.Add(otherCompany);
            await org.SaveChangesAsync();
        }

        // 1. Self-service employee (Own scope) can access My Performance endpoints, not HR/Manager endpoints
        using var employee = await CreateScopedUserAsync(
            admin,
            "perf.employee",
            OrganizationSeeder.DefaultEmployeeId,
            ScopeType.Own,
            PerformancePermissions.Own);

        Assert.Equal(HttpStatusCode.OK, (await employee.GetAsync("/api/performance/mine/plans")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/performance/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/performance/periods")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/performance/evaluations")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/performance/plans")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/performance/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync($"/api/performance/history/{OrganizationSeeder.DefaultEmployeeId}")).StatusCode);

        // 2. Team-scoped supervisor can access evaluations/plans/review-queue, but not HR-only endpoints
        using var supervisor = await CreateScopedUserAsync(
            admin,
            "perf.supervisor",
            OrganizationSeeder.DefaultEmployeeId,
            ScopeType.Team,
            PerformancePermissions.EvaluationsRead,
            PerformancePermissions.PlansRead,
            PerformancePermissions.PlansManage);

        Assert.Equal(HttpStatusCode.NotFound, (await supervisor.GetAsync($"/api/performance/evaluations/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await supervisor.GetAsync("/api/performance/plans")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.GetAsync("/api/performance/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.GetAsync("/api/performance/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.GetAsync("/api/performance/periods")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.GetAsync($"/api/performance/evaluations/{Guid.NewGuid()}/final-review")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.GetAsync($"/api/performance/history/{OrganizationSeeder.DefaultEmployeeId}")).StatusCode);

        // 3. Organization-scoped HR reader can access templates and overview in granted company, but not another company or multi-company header
        using var hrReader = await CreateScopedUserAsync(
            admin,
            "perf.hr",
            null,
            ScopeType.Organization,
            PerformancePermissions.TemplatesRead,
            PerformancePermissions.OverviewRead);

        Assert.Equal(HttpStatusCode.OK, (await hrReader.GetAsync("/api/performance/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hrReader.GetAsync("/api/performance/templates/options")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hrReader.GetAsync("/api/performance/templates/scales")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hrReader.GetAsync("/api/performance/templates/types")).StatusCode);

        hrReader.DefaultRequestHeaders.Remove("X-Company-Id");
        hrReader.DefaultRequestHeaders.Add("X-Company-Id", secondCompanyId.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await hrReader.GetAsync("/api/performance/templates")).StatusCode);

        hrReader.DefaultRequestHeaders.Remove("X-Company-Id");
        hrReader.DefaultRequestHeaders.Add("X-Company-Id", $"{Company.DefaultId},{secondCompanyId}");
        Assert.Equal(HttpStatusCode.Forbidden, (await hrReader.GetAsync("/api/performance/overview")).StatusCode);
    }
}
