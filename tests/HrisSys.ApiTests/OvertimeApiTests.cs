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
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Overtime.Application;
using Overtime.Infrastructure;

namespace HrisSys.ApiTests;

public sealed class OvertimeApiTests : WebApplicationFactory<Program>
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
            services.RemoveAll<IDbContextOptionsConfiguration<OvertimeDbContext>>();
            services.AddDbContext<OvertimeDbContext>(o => o.UseInMemoryDatabase(database + "-overtime"));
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
        await new IdentitySeeder(identity, new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        await new OvertimeSeeder(new OvertimeStore(scope.ServiceProvider.GetRequiredService<OvertimeDbContext>()))
            .SeedAsync([Company.DefaultId]);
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

    private async Task<HttpClient> CreateScopedUserAsync(HttpClient admin, string username, Guid? employeeId,
        ScopeType scopeType, params string[] permissionCodes)
    {
        var user = (await (await admin.PostAsJsonAsync("/api/users", new { username, password, employeeId }))
            .Content.ReadFromJsonAsync<UserResponse>())!;
        var role = (await (await admin.PostAsJsonAsync("/api/roles", new { name = username + "-role" }))
            .Content.ReadFromJsonAsync<RoleResponse>())!;
        var allPermissions = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var ids = allPermissions.Where(p => permissionCodes.Contains(p.Code)).Select(p => p.Id).ToArray();
        Assert.Equal(permissionCodes.Length, ids.Length);
        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions", new { ids, role.RowVersion }))
            .EnsureSuccessStatusCode();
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
    public async Task OvertimeReportingEndpointsEnforceAuthenticationRbacScopesAndCompanyIsolation()
    {
        var historyRoute = $"/api/overtime/employees/{OrganizationSeeder.DefaultEmployeeId}/history";
        using var anonymous = BrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/overtime/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(historyRoute)).StatusCode);

        using var admin = await StartAdminAsync();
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

        using var overviewReader = await CreateScopedUserAsync(admin, "overtime.overview", null,
            ScopeType.Organization, OvertimePermissions.OverviewRead);
        var overviewResponse = await overviewReader.GetAsync("/api/overtime/overview");
        Assert.Equal(HttpStatusCode.OK, overviewResponse.StatusCode);
        var overview = (await overviewResponse.Content.ReadFromJsonAsync<OvertimeOverview>())!;
        Assert.Equal(0, overview.Total.RequestedMinutes);
        Assert.Equal(0, overview.Total.ApprovedMinutes);
        Assert.Equal(0, overview.Total.VerifiedMinutes);
        Assert.Equal(HttpStatusCode.Forbidden, (await overviewReader.GetAsync(historyRoute)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await overviewReader.GetAsync("/api/overtime/requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await overviewReader.GetAsync("/api/overtime/verification")).StatusCode);

        overviewReader.DefaultRequestHeaders.Remove("X-Company-Id");
        overviewReader.DefaultRequestHeaders.Add("X-Company-Id", secondCompanyId.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await overviewReader.GetAsync("/api/overtime/overview")).StatusCode);
        overviewReader.DefaultRequestHeaders.Remove("X-Company-Id");
        overviewReader.DefaultRequestHeaders.Add("X-Company-Ids", $"{Company.DefaultId},{secondCompanyId}");
        Assert.Equal(HttpStatusCode.Forbidden, (await overviewReader.GetAsync("/api/overtime/overview")).StatusCode);

        using var historyReader = await CreateScopedUserAsync(admin, "overtime.history",
            OrganizationSeeder.DefaultEmployeeId, ScopeType.Own, OvertimePermissions.HistoryRead);
        var historyResponse = await historyReader.GetAsync(historyRoute);
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = (await historyResponse.Content.ReadFromJsonAsync<OvertimeEmployeeHistory>())!;
        Assert.Empty(history.Requests);
        Assert.Empty(history.ActualWork);
        Assert.Equal(HttpStatusCode.NotFound,
            (await historyReader.GetAsync($"/api/overtime/employees/{Guid.NewGuid()}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await historyReader.GetAsync("/api/overtime/overview")).StatusCode);
    }
}
