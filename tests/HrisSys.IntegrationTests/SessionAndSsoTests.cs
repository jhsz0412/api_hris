using System.Security.Cryptography;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace HrisSys.IntegrationTests;

public sealed class SessionAndSsoTests : IDisposable
{
    private readonly TestClock clock = new();
    private readonly FakeSsoBrowser ssoBrowser = new();
    private readonly ServiceProvider services;
    private readonly IServiceScope scope;
    private readonly IdentityDbContext db;
    private readonly AccountService accounts;
    private readonly ServiceAccountService serviceAccounts;
    private readonly SsoService sso;
    private readonly IPasswordService passwords;
    private readonly string adminPassword = Guid.NewGuid().ToString();

    public SessionAndSsoTests()
    {
        var database = Guid.NewGuid().ToString();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cors:Origin"] = "https://app.example.test",
            ["Sso:Enabled"] = "true",
            ["Sso:Providers:okta:Enabled"] = "true",
            ["Sso:Providers:okta:Name"] = "Okta",
            ["Sso:Providers:okta:Authority"] = "https://idp.example.test",
            ["Sso:Providers:okta:ClientId"] = "hris-client",
            ["Sso:Providers:okta:SecretReference"] = "OktaSecret",
            ["SsoSecrets:OktaSecret"] = "secret-value-for-tests"
        }).Build();

        services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(config)
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider())
            .AddDbContext<IdentityDbContext>(o => o.UseInMemoryDatabase(database))
            .AddSingleton(new IdentitySettings())
            .AddSingleton<IPasswordService, PasswordService>()
            .AddSingleton(new JwtSettings("HrisSys.Api", "ui_hris",
                new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), 15))
            .AddScoped<ITokenService, JwtTokenService>()
            .AddScoped<IEmployeeDirectory, FakeEmployeeDirectory>()
            .AddScoped<IIdentityRepository, IdentityRepository>()
            .AddScoped<AccountService>()
            .AddIdentityMfa()
            .AddIdentityRecovery(config)
            .AddIdentitySso(config)
            .AddServiceAccounts()
            .Replace(ServiceDescriptor.Scoped<ISsoBrowser>(_ => ssoBrowser))
            .BuildServiceProvider(validateScopes: true);

        scope = services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        serviceAccounts = scope.ServiceProvider.GetRequiredService<ServiceAccountService>();
        sso = scope.ServiceProvider.GetRequiredService<SsoService>();
        passwords = scope.ServiceProvider.GetRequiredService<IPasswordService>();
    }

    private async Task<User> SeedUserAsync(string username = "alice", bool withPassword = true, string? email = null)
    {
        var user = new User { Username = username };
        if (withPassword) user.ChangePassword(passwords.Hash(adminPassword));
        if (email is not null)
        {
            user.Configure(null, email, false);
            user.ConfirmEmail();
        }
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task RefreshRotatesTokensAndReuseRevokesEntireSessionChain()
    {
        await SeedUserAsync();
        var login = await accounts.LoginAsync(new("alice", adminPassword), default);
        Assert.NotNull(login?.RefreshSecret);
        var originalRefresh = login.RefreshSecret;

        var refreshed = await accounts.RefreshAsync(originalRefresh, default);
        Assert.NotNull(refreshed?.RefreshSecret);
        Assert.NotEqual(originalRefresh, refreshed.RefreshSecret);
        Assert.NotNull(await accounts.ValidateAsync(login.User!.Id, (await db.UserSessions.SingleAsync()).Id, default));

        // Reusing the already-consumed refresh token must revoke the session and its replacement token.
        Assert.Null(await accounts.RefreshAsync(originalRefresh, default));
        Assert.Null(await accounts.RefreshAsync(refreshed.RefreshSecret, default));
        var session = await db.UserSessions.SingleAsync();
        Assert.NotNull(session.RevokedAtUtc);
        Assert.Equal("RefreshReuseDetected", session.RevocationReason);
        Assert.True(await db.AuthenticationAuditLogs.AnyAsync(a => a.EventType == "RefreshReuseDetected" && a.Outcome == "Failure"));
    }

    [Fact]
    public async Task ConcurrentRefreshReadersCannotBothConsumeTheSameRefreshToken()
    {
        await SeedUserAsync();
        var login = await accounts.LoginAsync(new("alice", adminPassword), default);
        Assert.NotNull(login?.RefreshSecret);

        using var otherScope = services.CreateScope();
        var repoA = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
        var repoB = otherScope.ServiceProvider.GetRequiredService<IIdentityRepository>();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var digest = tokens.Digest(login.RefreshSecret!);

        var tokenA = await repoA.RefreshAsync(digest, default);
        var tokenB = await repoB.RefreshAsync(digest, default);
        Assert.NotNull(tokenA);
        Assert.NotNull(tokenB);

        var now = clock.GetUtcNow().UtcDateTime;
        tokenA.ConsumedAtUtc = now;
        tokenB.ConsumedAtUtc = now;
        Assert.True(await repoA.TryRotateAsync(default));
        Assert.False(await repoB.TryRotateAsync(default));
    }

    [Fact]
    public async Task RetentionCleanupScrubsOnlyExpiredSessionClientMetadata()
    {
        var user = await SeedUserAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        var oldSession = new UserSession
        {
            UserId = user.Id,
            AuthenticatedAtUtc = now.AddDays(-31),
            LastActivityAtUtc = now.AddDays(-31),
            AbsoluteExpiresAtUtc = now.AddDays(-30),
            AuthenticationMethod = "password",
            SecurityStampAtCreation = user.SecurityStamp,
            AccessVersion = user.AccessVersion(),
            CreatedIpAddress = "198.51.100.10",
            UserAgent = "OldAgent/1.0"
        };
        var recentSession = new UserSession
        {
            UserId = user.Id,
            AuthenticatedAtUtc = now.AddDays(-5),
            LastActivityAtUtc = now.AddDays(-5),
            AbsoluteExpiresAtUtc = now.AddDays(1),
            AuthenticationMethod = "password",
            SecurityStampAtCreation = user.SecurityStamp,
            AccessVersion = user.AccessVersion(),
            CreatedIpAddress = "198.51.100.20",
            UserAgent = "RecentAgent/1.0"
        };
        db.UserSessions.AddRange(oldSession, recentSession);
        await db.SaveChangesAsync();

        var repo = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
        var scrubbed = await repo.ScrubExpiredClientMetadataAsync(now.AddDays(-30), default);
        Assert.Equal(1, scrubbed);

        db.ChangeTracker.Clear();
        var updatedOld = await db.UserSessions.SingleAsync(s => s.Id == oldSession.Id);
        var updatedRecent = await db.UserSessions.SingleAsync(s => s.Id == recentSession.Id);
        Assert.Null(updatedOld.CreatedIpAddress);
        Assert.Null(updatedOld.UserAgent);
        Assert.Equal("198.51.100.20", updatedRecent.CreatedIpAddress);
        Assert.Equal("RecentAgent/1.0", updatedRecent.UserAgent);
    }

    [Fact]
    public async Task ServiceAccountSupportsOverlappingRotationRevocationAndScopeValidation()
    {
        var owner = await SeedUserAsync();
        var permission = new Permission { Code = "identity.users.read", Name = "read users", Module = "Identity" };
        db.Permissions.Add(permission);
        await db.SaveChangesAsync();

        var issued = await serviceAccounts.CreateAsync(owner.Id,
            new CreateServiceAccountRequest("SyncWorker", owner.Id, "Directory sync", null, null), default);
        var details = await serviceAccounts.GetAsync(issued.Id, default);
        Assert.Single(details.Credentials);

        await serviceAccounts.SetPermissionsAsync(issued.Id, owner.Id,
            new ServicePermissionsRequest([new ServicePermissionGrant(permission.Id, ScopeType.Organization, null)],
                details.Account.RowVersion), default);

        var rotated = await serviceAccounts.RotateAsync(issued.Id, owner.Id,
            new RotateServiceCredentialRequest(details.Account.RowVersion, null, 30), default);

        var firstToken = await serviceAccounts.AuthenticateAsync(new(issued.ClientId, issued.ClientSecret), default);
        var secondToken = await serviceAccounts.AuthenticateAsync(new(issued.ClientId, rotated.ClientSecret), default);
        Assert.NotNull(firstToken);
        Assert.NotNull(secondToken);
        Assert.NotNull(await serviceAccounts.ValidateAsync(issued.Id, issued.CredentialId, default));
        Assert.NotNull(await serviceAccounts.ValidateAsync(issued.Id, rotated.CredentialId, default));

        await serviceAccounts.RevokeAsync(issued.Id, issued.CredentialId, owner.Id,
            new RevokeServiceCredentialRequest(rotated.RowVersion), default);
        Assert.Null(await serviceAccounts.AuthenticateAsync(new(issued.ClientId, issued.ClientSecret), default));
        Assert.Null(await serviceAccounts.ValidateAsync(issued.Id, issued.CredentialId, default));
        Assert.NotNull(await serviceAccounts.ValidateAsync(issued.Id, rotated.CredentialId, default));

        Assert.DoesNotContain(await db.AuthenticationAuditLogs.ToListAsync(),
            a => (a.Metadata ?? "").Contains(issued.ClientSecret) || (a.Metadata ?? "").Contains(rotated.ClientSecret));
    }

    [Fact]
    public async Task SsoDoesNotAutoLinkByEmailAndRespectsLocalDeactivation()
    {
        var admin = await SeedUserAsync("admin");
        var local = await SeedUserAsync("local.user", withPassword: true, email: "shared@example.test");
        var externalOnly = await SeedUserAsync("sso.user", withPassword: false, email: "shared@example.test");

        Assert.NotNull(await sso.BeginAsync("okta", null, default));

        // Even though both users share the same email, an unlinked external subject cannot sign in.
        ssoBrowser.Next = new("okta", "https://idp.example.test", "ext-sub-1", null);
        Assert.Null(await sso.CompleteAsync(default));

        // Admin must have an active, recent session.
        var adminLogin = await accounts.LoginAsync(new("admin", adminPassword), default);
        Assert.NotNull(adminLogin);
        var activeAdminSession = await db.UserSessions.SingleAsync(s => s.UserId == admin.Id);
        var adminSession = new SsoSession(admin.Id, activeAdminSession.Id,
            new DateTimeOffset(activeAdminSession.AuthenticatedAtUtc, TimeSpan.Zero).ToUnixTimeSeconds());
        Assert.False(await sso.ProvisionAsync(adminSession, local.Id, "okta",
            new ProvisionExternalLoginRequest("https://idp.example.test", "ext-sub-1"), default));

        // Admin can provision an SSO login onto an unassigned external-only user.
        Assert.True(await sso.ProvisionAsync(adminSession, externalOnly.Id, "okta",
            new ProvisionExternalLoginRequest("https://idp.example.test", "ext-sub-1"), default));

        // Valid SSO sign-in works while the local user is active.
        ssoBrowser.Next = new("okta", "https://idp.example.test", "ext-sub-1", null);
        var ssoLogin = await sso.CompleteAsync(default);
        Assert.NotNull(ssoLogin);
        Assert.Equal(externalOnly.Id, ssoLogin.User!.Id);

        // Local deactivation blocks login even after successful external authentication.
        externalOnly.SetActive(false, "Suspended");
        await db.SaveChangesAsync();
        ssoBrowser.Next = new("okta", "https://idp.example.test", "ext-sub-1", null);
        Assert.Null(await sso.CompleteAsync(default));
    }

    [Fact]
    public async Task LastActiveSystemAdministratorCannotBeDeactivatedOrStripped()
    {
        await new IdentitySeeder(db, passwords).SeedAsync(adminPassword);
        var bootstrap = await db.Users.Include(u => u.Assignments).ThenInclude(a => a.Role).ThenInclude(r => r.Permissions)
            .Include(u => u.Assignments).ThenInclude(a => a.Scopes)
            .SingleAsync(u => u.Id == AdministrationService.AdministratorId);

        var secondAdmin = new User { Username = "sole.sysadmin" };
        secondAdmin.ChangePassword(passwords.Hash(adminPassword));
        var role = await db.Roles.Include(r => r.Permissions).SingleAsync(r => r.Id == AdministrationService.AdministratorRoleId);
        var assignment = new UserRole { UserId = secondAdmin.Id, RoleId = role.Id, Role = role };
        assignment.Scopes.Add(new UserRoleScope { UserRoleId = assignment.Id, ScopeType = ScopeType.Organization });
        secondAdmin.Assignments.Add(assignment);
        bootstrap.SetActive(false, "Retired");
        db.Users.Add(secondAdmin);
        db.CompanyMemberships.Add(new CompanyMembership
        {
            PrincipalId = secondAdmin.Id,
            CompanyId = CompanySecurity.DefaultCompanyId,
            IsActive = true
        });
        await db.SaveChangesAsync();

        var repo = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
        var directory = scope.ServiceProvider.GetRequiredService<IEmployeeDirectory>();
        var actionService = scope.ServiceProvider.GetRequiredService<AccountActionService>();
        var adminService = new AdministrationService(repo, passwords, directory, actionService, new TestPermissionReferences());

        var actor = new CurrentAccess
        {
            Id = AdministrationService.AdministratorId,
            CompanyId = CompanySecurity.DefaultCompanyId,
            SessionId = Guid.NewGuid(),
            Grants = [.. AdministrationService.InitialPermissions.Select(p => new Grant(p, ScopeType.Organization, null))]
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            adminService.SetStatusAsync(actor, secondAdmin.Id, new StatusRequest(false, "Test", secondAdmin.RowVersion), default));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            adminService.SetRolesAsync(actor, secondAdmin.Id, new UserRolesRequest([], secondAdmin.RowVersion), default));
    }

    public void Dispose()
    {
        scope.Dispose();
        services.Dispose();
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class TestPermissionReferences : IPermissionReferenceDirectory
    {
        public Task<bool> IsReferencedByNavigationAsync(string permissionCode, CancellationToken ct) =>
            Task.FromResult(false);
    }

    private sealed class FakeEmployeeDirectory : IEmployeeDirectory
    {
        public Task<bool> DepartmentExistsAsync(Guid id, CancellationToken ct) => Task.FromResult(false);
        public Task<Guid[]> MatchingEmployeesAsync(Guid[] own, Guid[] managers, Guid[] departments, CancellationToken ct) =>
            Task.FromResult(Array.Empty<Guid>());
        public Task<EmployeeAccess?> ResolveAsync(Guid employeeId, CancellationToken ct) => Task.FromResult<EmployeeAccess?>(null);
    }

    private sealed class FakeSsoBrowser : ISsoBrowser
    {
        public SsoProof? Next { get; set; }
        public Task<string?> BeginAsync(string providerKey, SsoSession? linkSession) =>
            Task.FromResult<string?>($"https://idp.example.test/authorize?provider={providerKey}");
        public Task<SsoProof?> TakeAsync()
        {
            var value = Next;
            Next = null;
            return Task.FromResult(value);
        }
    }
}
