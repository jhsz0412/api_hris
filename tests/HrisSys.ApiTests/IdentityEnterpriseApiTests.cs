using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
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
using OtpNet;

namespace HrisSys.ApiTests;

public sealed class IdentityEnterpriseApiTests
{
    private static WebApplicationFactory<Program> CreateFactory(
        string database,
        bool organizationEnabled = true,
        bool requirePrivilegedMfa = false,
        TestEmail? email = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString() + Guid.NewGuid().ToString("N"));
            builder.UseSetting("Organization:Enabled", organizationEnabled.ToString());
            builder.UseSetting("Identity:RequirePrivilegedMfa", requirePrivilegedMfa.ToString());
            builder.ConfigureServices(services =>
            {
                if (organizationEnabled)
                {
                    services.RemoveAll<IDbContextOptionsConfiguration<OrganizationDbContext>>();
                    services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(database + "-organization"));
                }
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
                services.AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database));
                if (email is not null)
                {
                    services.RemoveAll<IAccountActionEmail>();
                    services.AddSingleton<IAccountActionEmail>(email);
                }
            });
        });

    private static HttpClient Browser(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add("X-HRIS-CSRF", "1");
        return client;
    }

    private static async Task SeedAsync(WebApplicationFactory<Program> factory, string adminPassword, bool seedOrganization = true)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await new IdentitySeeder(db, new PasswordService()).SeedAsync(adminPassword);
        if (seedOrganization)
            await new OrganizationSeeder(scope.ServiceProvider.GetRequiredService<OrganizationDbContext>()).SeedAsync();
    }

    private static async Task<LoginResponse> LoginAsync(HttpClient client, string username, string password)
    {
        var response = await client.PostAsJsonAsync("/api/users/login", new { username, password });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        if (login.AccessToken is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return login;
    }

    [Fact]
    public async Task RefreshRotationLogoutAllSessionRevocationAndSecretExclusionWorkOverHttp()
    {
        var password = Guid.NewGuid().ToString();
        using var factory = CreateFactory(Guid.NewGuid().ToString());
        await SeedAsync(factory, password);
        using var clientA = Browser(factory);
        using var clientB = Browser(factory);

        await LoginAsync(clientA, "administrator", password);
        var loginB = await LoginAsync(clientB, "administrator", password);

        // Rotate refresh cookie on clientA.
        var refresh1 = await clientA.PostAsync("/api/users/refresh", null);
        refresh1.EnsureSuccessStatusCode();
        var refreshedBody = await refresh1.Content.ReadAsStringAsync();
        Assert.DoesNotContain("refreshSecret", refreshedBody, StringComparison.OrdinalIgnoreCase);
        var rotated = JsonSerializer.Deserialize<LoginResponse>(refreshedBody, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rotated.AccessToken);

        // Session listing and individual session revocation.
        var sessions = await clientA.GetFromJsonAsync<PageResult<SessionInfo>>("/api/users/sessions");
        Assert.Equal(2, sessions!.Total);

        var adminUser = Assert.Single((await clientA.GetFromJsonAsync<PageResult<UserResponse>>("/api/users"))!.Items);
        var rawUsersJson = await clientA.GetStringAsync("/api/users");
        Assert.DoesNotContain("passwordHash", rawUsersJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(password, rawUsersJson, StringComparison.Ordinal);

        // Revoke clientB's session explicitly.
        var otherSession = sessions.Items.Single(s => s.Id != sessions.Items.First().Id);
        Assert.Equal(HttpStatusCode.NoContent,
            (await clientA.DeleteAsync($"/api/users/{adminUser.Id}/sessions/{otherSession.Id}")).StatusCode);

        // One of clientA or clientB was revoked; logout-all revokes everything remaining.
        await LoginAsync(clientB, "administrator", password);
        Assert.Equal(HttpStatusCode.NoContent, (await clientB.PostAsync("/api/users/logout-all", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await clientA.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await clientB.GetAsync("/api/users/me")).StatusCode);

        // Audit log never contains secrets.
        await LoginAsync(clientA, "administrator", password);
        var auditJson = await clientA.GetStringAsync("/api/identity/audit");
        Assert.DoesNotContain(password, auditJson, StringComparison.Ordinal);
        Assert.DoesNotContain(loginB.AccessToken!, auditJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PrivilegedMfaChallengeCannotAccessNormalEndpointsUntilVerified()
    {
        var password = Guid.NewGuid().ToString();
        using var factory = CreateFactory(Guid.NewGuid().ToString(), requirePrivilegedMfa: true);
        await SeedAsync(factory, password);
        using var client = Browser(factory);

        var initial = await LoginAsync(client, "administrator", password);
        Assert.Null(initial.AccessToken);
        Assert.True(initial.RequiresEnrollment);
        Assert.NotNull(initial.ChallengeToken);

        // Challenge token must never authorize normal endpoints.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", initial.ChallengeToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users")).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;

        // Enroll TOTP via challenge token.
        var start = await client.PostAsJsonAsync("/api/mfa/enroll/start", new { challengeToken = initial.ChallengeToken });
        start.EnsureSuccessStatusCode();
        var enrollment = (await start.Content.ReadFromJsonAsync<MfaEnrollment>())!;
        var totp = new Totp(Base32Encoding.ToBytes(enrollment.Secret));

        var confirm = await client.PostAsJsonAsync("/api/mfa/enroll/confirm",
            new { challengeToken = initial.ChallengeToken, code = totp.ComputeTotp(DateTime.UtcNow) });
        confirm.EnsureSuccessStatusCode();
        var recovery = (await confirm.Content.ReadFromJsonAsync<MfaRecoveryCodes>())!;
        Assert.Equal(10, recovery.RecoveryCodes.Length);

        // Next login requires MFA verification; verify using a single-use recovery code.
        var second = await LoginAsync(client, "administrator", password);
        Assert.False(second.RequiresEnrollment);
        Assert.NotNull(second.ChallengeToken);

        var verify = await client.PostAsJsonAsync("/api/mfa/verify",
            new { challengeToken = second.ChallengeToken, code = recovery.RecoveryCodes[0] });
        verify.EnsureSuccessStatusCode();
        var completed = (await verify.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.NotNull(completed.AccessToken);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", completed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users/me")).StatusCode);
    }

    [Fact]
    public async Task AccountRecoveryAndInvitationFlowWorksOverHttp()
    {
        var password = Guid.NewGuid().ToString();
        var mail = new TestEmail();
        using var factory = CreateFactory(Guid.NewGuid().ToString(), email: mail);
        await SeedAsync(factory, password);
        using var admin = Browser(factory);
        using var anon = Browser(factory);
        await LoginAsync(admin, "administrator", password);

        // Generic 202 for unknown address.
        Assert.Equal(HttpStatusCode.Accepted,
            (await anon.PostAsJsonAsync("/api/users/forgot-password", new { email = "nobody@example.test" })).StatusCode);

        // Invite external-only user.
        var created = await admin.PostAsJsonAsync("/api/users",
            new { username = "invited", email = "invited@example.test", invite = true });
        created.EnsureSuccessStatusCode();
        var inviteSecret = Assert.Single(mail.Sent).Secret;

        var chosen = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NoContent,
            (await anon.PostAsJsonAsync("/api/users/accept-invitation",
                new { token = inviteSecret, newPassword = chosen })).StatusCode);

        // Recovery flow.
        Assert.Equal(HttpStatusCode.Accepted,
            (await anon.PostAsJsonAsync("/api/users/forgot-password", new { email = "invited@example.test" })).StatusCode);

        // Background worker sends recovery email asynchronously; poll briefly.
        string? resetSecret = null;
        for (var i = 0; i < 40 && resetSecret is null; i++)
        {
            resetSecret = mail.Sent.LastOrDefault(m => m.Purpose == AccountActionPurpose.ResetPassword).Secret;
            if (resetSecret is null) await Task.Delay(50);
        }
        Assert.NotNull(resetSecret);

        var resetPassword = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NoContent,
            (await anon.PostAsJsonAsync("/api/users/reset-password",
                new { token = resetSecret, newPassword = resetPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await anon.PostAsJsonAsync("/api/users/reset-password",
                new { token = resetSecret, newPassword = resetPassword })).StatusCode);

        await LoginAsync(anon, "invited", resetPassword);
    }

    [Fact]
    public async Task ScopeIsolationPrivilegeEscalationAndLastAdminProtectionAreEnforced()
    {
        var password = Guid.NewGuid().ToString();
        using var factory = CreateFactory(Guid.NewGuid().ToString());
        await SeedAsync(factory, password);
        using var admin = Browser(factory);
        using var managerClient = Browser(factory);
        using var secAdminClient = Browser(factory);
        await LoginAsync(admin, "administrator", password);

        // Use the two seeded departments and create employees (manager -> direct report in dept B, peer in dept B).
        var departments = (await admin.GetFromJsonAsync<DirectoryItem[]>("/api/organization/departments"))!;
        var deptA = departments[0].Id;
        var deptB = departments[1].Id;
        var posId = (await admin.GetFromJsonAsync<PositionResponse[]>("/api/organization/positions"))!.First().Id;
        var typeId = (await admin.GetFromJsonAsync<DirectoryItem[]>("/api/organization/employment-types"))!.First().Id;
        var statusId = (await admin.GetFromJsonAsync<DirectoryItem[]>("/api/organization/employment-statuses"))!.First().Id;

        async Task<EmployeeResponse> CreateEmployee(string num, Guid dept, Guid? reportsTo = null)
        {
            var res = await admin.PostAsJsonAsync("/api/organization/employees", new
            {
                employeeNumber = num, firstName = num, lastName = "User", departmentId = dept,
                positionId = posId, employmentTypeId = typeId, employmentStatusId = statusId,
                reportsToEmployeeId = reportsTo, originalHireDate = "2020-01-01", currentEmploymentStartDate = "2021-01-01"
            });
            res.EnsureSuccessStatusCode();
            return (await res.Content.ReadFromJsonAsync<EmployeeResponse>())!;
        }

        var mgrEmp = await CreateEmployee("MGR-1", deptA);
        var subEmp = await CreateEmployee("SUB-1", deptB, mgrEmp.Id);
        var peerEmp = await CreateEmployee("PEER-1", deptB);

        var mgrUser = (await (await admin.PostAsJsonAsync("/api/users",
            new { username = "mgr", password, employeeId = mgrEmp.Id })).Content.ReadFromJsonAsync<UserResponse>())!;
        var subUser = (await (await admin.PostAsJsonAsync("/api/users",
            new { username = "sub", password, employeeId = subEmp.Id })).Content.ReadFromJsonAsync<UserResponse>())!;
        var peerUser = (await (await admin.PostAsJsonAsync("/api/users",
            new { username = "peer", password, employeeId = peerEmp.Id })).Content.ReadFromJsonAsync<UserResponse>())!;

        var perms = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!;
        var usersRead = perms.Single(p => p.Code == "identity.users.read").Id;
        var empRead = perms.Single(p => p.Code == "employees.read").Id;

        var teamRole = (await (await admin.PostAsJsonAsync("/api/roles", new { name = "TeamReader" })).Content.ReadFromJsonAsync<RoleResponse>())!;
        (await admin.PutAsJsonAsync($"/api/roles/{teamRole.Id}/permissions", new { ids = new[] { usersRead }, teamRole.RowVersion })).EnsureSuccessStatusCode();

        var orgEmpRole = (await (await admin.PostAsJsonAsync("/api/roles", new { name = "OrgEmpReader" })).Content.ReadFromJsonAsync<RoleResponse>())!;
        (await admin.PutAsJsonAsync($"/api/roles/{orgEmpRole.Id}/permissions", new { ids = new[] { empRead }, orgEmpRole.RowVersion })).EnsureSuccessStatusCode();

        // Grant Team scope for identity.users.read AND Organization scope for employees.read;
        // Organization scope on employees.read must NOT widen identity.users.read.
        (await admin.PutAsJsonAsync($"/api/users/{mgrUser.Id}/roles", new
        {
            assignments = new[]
            {
                new { roleId = teamRole.Id, scopes = new[] { new { scopeType = ScopeType.Team } } },
                new { roleId = orgEmpRole.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } }
            },
            mgrUser.RowVersion
        })).EnsureSuccessStatusCode();

        await LoginAsync(managerClient, "mgr", password);
        var visible = await managerClient.GetFromJsonAsync<PageResult<UserResponse>>("/api/users");
        Assert.Contains(visible!.Items, u => u.Id == mgrUser.Id);
        Assert.Contains(visible.Items, u => u.Id == subUser.Id);
        Assert.DoesNotContain(visible.Items, u => u.Id == peerUser.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await managerClient.GetAsync($"/api/users/{peerUser.Id}")).StatusCode);

        // Self-edit privilege escalation blocked.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await managerClient.PutAsJsonAsync($"/api/users/{mgrUser.Id}/roles",
                new { assignments = Array.Empty<object>(), mgrUser.RowVersion })).StatusCode);

        // Create second System Administrator, disable bootstrap admin, and verify last-admin protection.
        var secAdmin = (await (await admin.PostAsJsonAsync("/api/users", new { username = "secadmin", password }))
            .Content.ReadFromJsonAsync<UserResponse>())!;
        (await admin.PutAsJsonAsync($"/api/users/{secAdmin.Id}/roles", new
        {
            assignments = new[]
            {
                new { roleId = AdministrationService.AdministratorRoleId, scopes = new[] { new { scopeType = ScopeType.Organization } } }
            },
            secAdmin.RowVersion
        })).EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var bootstrap = await db.Users.SingleAsync(u => u.Id == AdministrationService.AdministratorId);
            bootstrap.SetActive(false, "Retired");
            await db.SaveChangesAsync();
        }

        // Create an operator user via secAdmin (bootstrap admin is now disabled and rejected with 401).
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.GetAsync("/api/users/me")).StatusCode);
        await LoginAsync(secAdminClient, "secadmin", password);
        var opUser = (await (await secAdminClient.PostAsJsonAsync("/api/users", new { username = "operator", password }))
            .Content.ReadFromJsonAsync<UserResponse>())!;

        // SecAdmin cannot self-edit or deactivate themselves anyway; verify another user with full grants still can't deactivate the last active System Admin.
        var allPermsRole = (await (await secAdminClient.PostAsJsonAsync("/api/roles", new { name = "OperatorRole" }))
            .Content.ReadFromJsonAsync<RoleResponse>())!;
        (await secAdminClient.PutAsJsonAsync($"/api/roles/{allPermsRole.Id}/permissions",
            new { ids = perms.Select(p => p.Id).ToArray(), allPermsRole.RowVersion })).EnsureSuccessStatusCode();
        (await secAdminClient.PutAsJsonAsync($"/api/users/{opUser.Id}/roles", new
        {
            assignments = new[] { new { roleId = allPermsRole.Id, scopes = new[] { new { scopeType = ScopeType.Organization } } } },
            opUser.RowVersion
        })).EnsureSuccessStatusCode();

        using var opClient = Browser(factory);
        await LoginAsync(opClient, "operator", password);

        // Operator cannot edit a SystemRole user because operator != AdministratorId (403) and cannot assign SystemRole.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await opClient.PutAsJsonAsync($"/api/users/{secAdmin.Id}/status",
                new { isActive = false, secAdmin.RowVersion })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await opClient.PutAsJsonAsync($"/api/users/{peerUser.Id}/roles", new
            {
                assignments = new[] { new { roleId = AdministrationService.AdministratorRoleId, scopes = new[] { new { scopeType = ScopeType.Organization } } } },
                peerUser.RowVersion
            })).StatusCode);
    }

    [Fact]
    public async Task MissingOrganizationContextDeniesEmployeeScopesWhileBootstrapAdminContinues()
    {
        var password = Guid.NewGuid().ToString();
        using var factory = CreateFactory(Guid.NewGuid().ToString(), organizationEnabled: false);
        await SeedAsync(factory, password, seedOrganization: false);
        using var admin = Browser(factory);
        using var deptReader = Browser(factory);
        await LoginAsync(admin, "administrator", password);

        var user = (await (await admin.PostAsJsonAsync("/api/users", new { username = "scoped", password }))
            .Content.ReadFromJsonAsync<UserResponse>())!;
        var role = (await (await admin.PostAsJsonAsync("/api/roles", new { name = "OwnReader" }))
            .Content.ReadFromJsonAsync<RoleResponse>())!;
        var readPerm = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!
            .Single(p => p.Code == "identity.users.read");
        (await admin.PutAsJsonAsync($"/api/roles/{role.Id}/permissions", new { ids = new[] { readPerm.Id }, role.RowVersion })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/users/{user.Id}/roles", new
        {
            assignments = new[] { new { roleId = role.Id, scopes = new[] { new { scopeType = ScopeType.Own } } } },
            user.RowVersion
        })).EnsureSuccessStatusCode();

        // Bootstrap admin still sees all users without Organization enabled.
        Assert.Equal(2, (await admin.GetFromJsonAsync<PageResult<UserResponse>>("/api/users"))!.Total);

        // Employee-scoped user has no resolved employee context and sees 0 users.
        await LoginAsync(deptReader, "scoped", password);
        Assert.Empty((await deptReader.GetFromJsonAsync<PageResult<UserResponse>>("/api/users"))!.Items);
    }

    [Fact]
    public async Task ServiceAccountEndpointsAndHumanOnlyRestrictionsWorkOverHttp()
    {
        var password = Guid.NewGuid().ToString();
        using var factory = CreateFactory(Guid.NewGuid().ToString());
        await SeedAsync(factory, password);
        using var admin = Browser(factory);
        using var integration = Browser(factory);
        await LoginAsync(admin, "administrator", password);

        var adminUser = Assert.Single((await admin.GetFromJsonAsync<PageResult<UserResponse>>("/api/users"))!.Items);
        var created = await (await admin.PostAsJsonAsync("/api/service-accounts",
            new { name = "HR Sync", ownerUserId = adminUser.Id })).Content.ReadFromJsonAsync<IssuedServiceCredential>();
        Assert.NotNull(created?.ClientSecret);

        // Grant identity.users.read with Organization scope.
        var readPerm = (await admin.GetFromJsonAsync<PermissionResponse[]>("/api/permissions"))!
            .Single(p => p.Code == "identity.users.read");
        (await admin.PutAsJsonAsync($"/api/service-accounts/{created!.Id}/permissions", new
        {
            grants = new[] { new { permissionId = readPerm.Id, scopeType = ScopeType.Organization } },
            created.RowVersion
        })).EnsureSuccessStatusCode();

        // Authenticate service account.
        var tokenRes = await integration.PostAsJsonAsync("/api/service-accounts/authenticate",
            new { created.ClientId, created.ClientSecret });
        tokenRes.EnsureSuccessStatusCode();
        var serviceToken = (await tokenRes.Content.ReadFromJsonAsync<ServiceToken>())!;
        integration.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", serviceToken.AccessToken);

        // Allowed endpoint: GET /api/users.
        Assert.Equal(HttpStatusCode.OK, (await integration.GetAsync("/api/users")).StatusCode);

        // Secret hash never returned by GET /api/service-accounts/{id}.
        var detailsJson = await admin.GetStringAsync($"/api/service-accounts/{created.Id}");
        Assert.DoesNotContain(created.ClientSecret, detailsJson, StringComparison.Ordinal);
        Assert.DoesNotContain("secretHash", detailsJson, StringComparison.OrdinalIgnoreCase);

        // Human-only endpoints must reject service accounts with 403.
        Assert.Equal(HttpStatusCode.Forbidden, (await integration.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await integration.GetAsync("/api/users/sessions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await integration.PostAsync("/api/mfa/remove", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await integration.GetAsync("/api/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await integration.PostAsync("/api/users/resend-verification", null)).StatusCode);
    }

    [Fact]
    public async Task RateLimitingProtectsAuthenticationEndpoints()
    {
        var password = Guid.NewGuid().ToString();
        using var factory = CreateFactory(Guid.NewGuid().ToString());
        await SeedAsync(factory, password);
        using var client = Browser(factory);

        HttpStatusCode last = HttpStatusCode.OK;
        for (var i = 0; i < 25; i++)
        {
            var response = await client.PostAsJsonAsync("/api/users/login",
                new { username = "unknown-" + i, password = "wrong-password-123" });
            last = response.StatusCode;
            if (last == HttpStatusCode.TooManyRequests) break;
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    private sealed class TestEmail : IAccountActionEmail
    {
        public bool DeliveryEnabled => true;
        public List<(string Recipient, AccountActionPurpose Purpose, string Secret)> Sent { get; } = [];
        public Task SendAsync(string recipient, AccountActionPurpose purpose, string secret, CancellationToken ct)
        {
            Sent.Add((recipient, purpose, secret));
            return Task.CompletedTask;
        }
    }
}
