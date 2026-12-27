using Identity.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Application.DTOs;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Identity.Application.DTOs;
using Identity.Application.Services;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HrisSys.ApiTests;

public sealed class IdentityTests : WebApplicationFactory<Program>
{
    private readonly string database = Guid.NewGuid().ToString();
    private readonly string password = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString());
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
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await new IdentitySeeder(db, new PasswordService()).SeedAsync(password);
        await new IdentitySeeder(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), new PasswordService()).GrantGroupAdministratorAsync();
        await OrganizationTestSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>());
        return client;
    }

    private async Task LoginAsync(HttpClient client, string username = "administrator", string? secret = null)
    {
        var result = await client.PostAsJsonAsync("/api/users/login", new { username, password = secret ?? password });
        result.EnsureSuccessStatusCode();
        var session = await result.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
    }

    [Fact]
    public async Task RequiredPasswordChangeSuppressesGrantsUntilPasswordIsChanged()
    {
        using var client = await StartAsync();
        using var member = CreateBrowserClient();
        await LoginAsync(client);
        var created = await (await client.PostAsJsonAsync("/api/users",
            new { username = "member", password, mustChangePassword = true })).Content.ReadFromJsonAsync<UserResponse>();
        Assert.NotNull(created);
        await LoginAsync(member, "member");
        var profile = await member.GetFromJsonAsync<Profile>("/api/users/me");
        Assert.True(profile!.MustChangePassword);
        Assert.Empty(profile.Permissions);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/users")).StatusCode);
        var next = Guid.NewGuid().ToString();
        (await member.PostAsJsonAsync("/api/users/change-password", new { currentPassword = password, newPassword = next })).EnsureSuccessStatusCode();
        await LoginAsync(member, "member", next);
        var updatedProfile = await member.GetFromJsonAsync<Profile>("/api/users/me");
        Assert.False(updatedProfile!.MustChangePassword);
    }

    [Fact]
    public async Task LockoutInvalidatesSessionsAndBlocksCorrectCredentials()
    {
        using var client = await StartAsync();
        await LoginAsync(client);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var response = await client.PostAsJsonAsync("/api/users/login", new { username = "administrator", password = Guid.NewGuid().ToString() });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
        var retry = await client.PostAsJsonAsync("/api/users/login", new { username = "administrator", password });
        Assert.Equal(HttpStatusCode.Unauthorized, retry.StatusCode);
    }

    [Fact]
    public async Task LinkedEmployeeResolvesDepartmentAndArchiveCutsOffAccess()
    {
        using var admin = await StartAsync();
        using var member = CreateBrowserClient();
        await LoginAsync(admin);
        const string path = "/api/organization/";
        async Task<Guid> FirstId(string resource) =>
            (await admin.GetFromJsonAsync<DirectoryItem[]>(path + resource))!.First().Id;
        var departmentId = await FirstId("departments");
        var input = new
        {
            employeeNumber = "HR-01", firstName = "Test", lastName = "Employee", departmentId,
            positionId = await FirstId("positions"), employmentTypeId = await FirstId("employment-types"),
            employmentStatusId = await FirstId("employment-statuses"),
            originalHireDate = "2020-01-01", currentEmploymentStartDate = "2021-01-01"
        };
        var result = await admin.PostAsJsonAsync(path + "employees", input);
        result.EnsureSuccessStatusCode();
        var employee = (await result.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        var account = await admin.PostAsJsonAsync("/api/users", new { username = "Member", password, employeeId = employee.Id });
        account.EnsureSuccessStatusCode();
        await LoginAsync(member, "member");
        var profile = await member.GetFromJsonAsync<Profile>("/api/users/me");
        Assert.Equal(departmentId, profile!.DepartmentId);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync(path + "employees")).StatusCode);
        var archive = await admin.PostAsJsonAsync(path + $"employees/{employee.Id}/archive", new { employee.RowVersion });
        archive.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.PostAsJsonAsync("/api/users/login",
            new { username = "member", password })).StatusCode);
        Assert.DoesNotContain((await admin.GetFromJsonAsync<EmployeeResponse[]>(path + "employees"))!, e => e.Id == employee.Id);
    }

    [Fact]
    public async Task SwaggerHealthAndValidationAreAvailable()
    {
        using var client = await StartAsync();
        Assert.Contains("/api/users/login", await client.GetStringAsync("/swagger/v1/swagger.json"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/users/login", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/users/login",
            new { username = "administrator", password = Guid.NewGuid().ToString() })).StatusCode);
    }

    [Fact]
    public async Task ExpiredTokenIsRejectedEvenWithAValidSignatureAndCurrentGrants()
    {
        using var client = await StartAsync();
        await LoginAsync(client);
        var jwt = Services.GetRequiredService<JwtSettings>();
        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var original = handler.ReadJwtToken(client.DefaultRequestHeaders.Authorization!.Parameter);
        var claims = original.Claims.Where(c => c.Type is "sub" or "jti" or "sid" or "principal_type" or "auth_time");
        var expired = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(jwt.Issuer, jwt.Audience,
            claims, DateTime.UtcNow.AddMinutes(-15), DateTime.UtcNow.AddSeconds(-1),
            new Microsoft.IdentityModel.Tokens.SigningCredentials(jwt.Key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", handler.WriteToken(expired));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
    }

    [Fact]
    public async Task LogoutRevokesOneTokenAndPasswordChangeRevokesAll()
    {
        using var client = await StartAsync();
        using var second = CreateBrowserClient();
        await LoginAsync(client);
        await LoginAsync(second);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/users/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
        await LoginAsync(client);
        var next = Guid.NewGuid().ToString();
        (await second.PostAsJsonAsync("/api/users/change-password", new { currentPassword = password, newPassword = next })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/users/me")).StatusCode);
        await LoginAsync(client, secret: next);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users/me")).StatusCode);
    }

    [Fact]
    public async Task BootstrapAccountCannotBeLockedOutThroughAdministration()
    {
        using var client = await StartAsync();
        await LoginAsync(client);
        var page = await client.GetFromJsonAsync<PageResult<UserResponse>>("/api/users");
        var user = Assert.Single(page!.Items);
        var role = Assert.Single(user.RoleIds);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/users/{user.Id}/status",
            new { isActive = false, user.RowVersion })).StatusCode);
        var empty = new { assignments = Array.Empty<object>(), user.RowVersion };
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/users/{user.Id}/roles", empty)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/roles/{role}/permissions",
            new { ids = Array.Empty<Guid>() })).StatusCode);
    }

    [Fact]
    public async Task RoleAndUserCrudEnforcesUniquenessAssignmentAndSafetyRules()
    {
        using var client = await StartAsync();
        await LoginAsync(client);

        var createdRole = await client.PostAsJsonAsync("/api/roles", new { name = "Temp Role", description = "Temporary" });
        createdRole.EnsureSuccessStatusCode();
        var role = (await createdRole.Content.ReadFromJsonAsync<RoleResponse>())!;
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync("/api/roles", new { name = "temp role" })).StatusCode);

        var createdUser = await (await client.PostAsJsonAsync("/api/users", new { username = "temp.user", password }))
            .Content.ReadFromJsonAsync<UserResponse>();
        Assert.NotNull(createdUser);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PostAsJsonAsync("/api/users", new { username = "TEMP.USER", password })).StatusCode);

        // A role assigned to a user cannot be deleted until the grant is removed.
        (await client.PutAsJsonAsync($"/api/users/{createdUser!.Id}/roles", new
        {
            assignments = new[] { new { roleId = role.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } } },
            createdUser.RowVersion
        })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/roles/{role.Id}")).StatusCode);
        var refreshed = await client.GetFromJsonAsync<UserResponse>($"/api/users/{createdUser.Id}");
        (await client.PutAsJsonAsync($"/api/users/{createdUser.Id}/roles", new
        {
            assignments = Array.Empty<object>(),
            refreshed!.RowVersion
        })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/roles/{role.Id}")).StatusCode);
        Assert.DoesNotContain((await client.GetFromJsonAsync<RoleResponse[]>("/api/roles"))!, r => r.Id == role.Id);

        // A user can be deleted, but the bootstrap administrator cannot be deleted.
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/users/{createdUser.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/users/{createdUser.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.DeleteAsync($"/api/users/{AdministrationService.AdministratorId}")).StatusCode);
    }

    [Fact]
    public async Task AuditLogDeletePurgeAndRetentionSettingsAreEnforced()
    {
        using var admin = await StartAsync();
        await LoginAsync(admin);
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.AuthenticationAuditLogs.Add(new AuthenticationAuditLog
            {
                OccurredAtUtc = DateTime.UtcNow.AddDays(-45), EventType = "OldAuditEvent", Outcome = "Success"
            });
            db.AuthenticationAuditLogs.Add(new AuthenticationAuditLog
            {
                OccurredAtUtc = DateTime.UtcNow.AddDays(-200), EventType = "SixMonthAuditEvent", Outcome = "Success"
            });
            db.AuthenticationAuditLogs.Add(new AuthenticationAuditLog
            {
                OccurredAtUtc = DateTime.UtcNow.AddDays(-10), EventType = "RecentAuditEvent", Outcome = "Success"
            });
            await db.SaveChangesAsync();
        }

        var policy = await admin.GetFromJsonAsync<AuditRetentionResponse>("/api/identity/audit/retention");
        Assert.NotNull(policy);
        Assert.True(policy!.IsEnabled);
        Assert.Equal(30, policy.Value);
        Assert.Equal(AuditRetentionUnit.Days, policy.Unit);

        var updated = await admin.PutAsJsonAsync("/api/identity/audit/retention", new
        {
            isEnabled = true, value = 6, unit = AuditRetentionUnit.Months, policy.RowVersion
        });
        updated.EnsureSuccessStatusCode();
        var updatedPolicy = (await updated.Content.ReadFromJsonAsync<AuditRetentionResponse>())!;
        Assert.Equal(6, updatedPolicy.Value);
        Assert.Equal(AuditRetentionUnit.Months, updatedPolicy.Unit);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/identity/audit/retention",
            new { isEnabled = true, value = 121, unit = AuditRetentionUnit.Months, updatedPolicy.RowVersion })).StatusCode);

        var monthsPurge = await admin.PostAsJsonAsync("/api/identity/audit/purge",
            new { value = 6, unit = AuditRetentionUnit.Months });
        monthsPurge.EnsureSuccessStatusCode();
        var monthsPurged = (await monthsPurge.Content.ReadFromJsonAsync<AuditPurgeResult>())!;
        Assert.True(monthsPurged.Deleted >= 1);
        var afterMonths = await admin.GetFromJsonAsync<PageResult<AuditInfo>>("/api/identity/audit?search=AuditEvent&pageSize=100");
        Assert.DoesNotContain(afterMonths!.Items, e => e.EventType == "SixMonthAuditEvent");
        Assert.Contains(afterMonths.Items, e => e.EventType == "OldAuditEvent");
        Assert.Contains(afterMonths.Items, e => e.EventType == "RecentAuditEvent");

        var purge = await admin.PostAsJsonAsync("/api/identity/audit/purge",
            new { value = 30, unit = AuditRetentionUnit.Days });
        purge.EnsureSuccessStatusCode();
        var purged = (await purge.Content.ReadFromJsonAsync<AuditPurgeResult>())!;
        Assert.True(purged.Deleted >= 1);
        var afterPurge = await admin.GetFromJsonAsync<PageResult<AuditInfo>>("/api/identity/audit?search=AuditEvent&pageSize=100");
        Assert.DoesNotContain(afterPurge!.Items, e => e.EventType == "OldAuditEvent");
        Assert.Contains(afterPurge.Items, e => e.EventType == "RecentAuditEvent");

        var entryToDelete = afterPurge.Items.First(e => e.EventType == "RecentAuditEvent");
        using var member = CreateBrowserClient();
        (await admin.PostAsJsonAsync("/api/users", new { username = "auditor.member", password })).EnsureSuccessStatusCode();
        await LoginAsync(member, "auditor.member");
        Assert.Equal(HttpStatusCode.Forbidden, (await member.DeleteAsync($"/api/identity/audit/{entryToDelete.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync("/api/identity/audit/purge",
            new { value = 30, unit = AuditRetentionUnit.Days })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/identity/audit/{entryToDelete.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/identity/audit/{entryToDelete.Id}")).StatusCode);

        var deleteAll = await admin.DeleteAsync("/api/identity/audit");
        deleteAll.EnsureSuccessStatusCode();
        var deleteAllResult = (await deleteAll.Content.ReadFromJsonAsync<AuditPurgeResult>())!;
        Assert.True(deleteAllResult.Deleted >= 1);
        var remaining = await admin.GetFromJsonAsync<PageResult<AuditInfo>>("/api/identity/audit");
        Assert.DoesNotContain(remaining!.Items, e => e.EventType == "RecentAuditEvent");
        Assert.Single(remaining.Items);
        Assert.Equal("AuditLogPurged", remaining.Items[0].EventType);
    }

    [Fact]
    public async Task PermissionAndStatusChangesTakeEffectOnNextRequest()
    {
        using var admin = await StartAsync();
        using var member = CreateBrowserClient();
        await LoginAsync(admin);
        var user = await (await admin.PostAsJsonAsync("/api/users", new { username = "member", password }))
            .Content.ReadFromJsonAsync<UserResponse>();
        var role = await (await admin.PostAsJsonAsync("/api/roles", new { name = "Reader" }))
            .Content.ReadFromJsonAsync<RoleResponse>();
        var read = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!.Single(p => p.Code == "identity.users.read");
        await LoginAsync(member, "member");
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/users")).StatusCode);
        (await admin.PutAsJsonAsync($"/api/users/{user!.Id}/roles", new
        {
            assignments = new[] { new { roleId = role!.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } } },
            user.RowVersion
        })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/users")).StatusCode);
        await LoginAsync(member, "member");
        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions", new { ids = new[] { read.Id }, role.RowVersion })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/users")).StatusCode);
        await LoginAsync(member, "member");
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync("/api/roles", new { name = "Denied" })).StatusCode);
        var refreshedUser = await admin.GetFromJsonAsync<UserResponse>($"/api/users/{user.Id}");
        (await admin.PutAsJsonAsync($"/api/users/{user.Id}/status", new { isActive = false, refreshedUser!.RowVersion })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/users/me")).StatusCode);
    }
}
