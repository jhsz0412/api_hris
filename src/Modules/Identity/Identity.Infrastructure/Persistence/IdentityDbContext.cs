using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options, IHttpContextAccessor? http = null)
    : DbContext(options)
{
    public DbSet<CompanyMembership> CompanyMemberships => Set<CompanyMembership>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserPasswordCredential> UserPasswordCredentials => Set<UserPasswordCredential>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<UserRoleScope> UserRoleScopes => Set<UserRoleScope>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AccountActionToken> AccountActionTokens => Set<AccountActionToken>();
    public DbSet<UserMfaMethod> UserMfaMethods => Set<UserMfaMethod>();
    public DbSet<MfaRecoveryCode> MfaRecoveryCodes => Set<MfaRecoveryCode>();
    public DbSet<AuthenticationChallenge> AuthenticationChallenges => Set<AuthenticationChallenge>();
    public DbSet<ExternalIdentityProvider> ExternalIdentityProviders => Set<ExternalIdentityProvider>();
    public DbSet<UserExternalLogin> UserExternalLogins => Set<UserExternalLogin>();
    public DbSet<ServiceAccount> ServiceAccounts => Set<ServiceAccount>();
    public DbSet<ServiceAccountCredential> ServiceAccountCredentials => Set<ServiceAccountCredential>();
    public DbSet<ServiceAccountPermission> ServiceAccountPermissions => Set<ServiceAccountPermission>();
    public DbSet<ServiceAccountPermissionScope> ServiceAccountPermissionScopes => Set<ServiceAccountPermissionScope>();
    public DbSet<AuthenticationAuditLog> AuthenticationAuditLogs => Set<AuthenticationAuditLog>();
    public DbSet<AuditRetentionPolicy> AuditRetentionPolicies => Set<AuditRetentionPolicy>();
    // Retain historical data from the pre-session model.
    public DbSet<RevokedToken> RevokedTokens => Set<RevokedToken>();
    public DbSet<AuditEntry> AuditLogs => Set<AuditEntry>();

    private HttpContext? Request => http?.HttpContext;
    private Guid? Subject => Guid.TryParse(Request?.User.FindFirst("sub")?.Value, out var id) ? id : null;
    private bool IsService => Request?.User.HasClaim("principal_type", "service") == true;
    public Guid? Actor => IsService ? null : Subject;
    private string? ClientIp => TrimTo(Request?.Connection.RemoteIpAddress?.ToString(), 45);
    private string? ClientUserAgent => TrimTo(Request?.Request.Headers.UserAgent.ToString(), 256);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("Identity");
        modelBuilder.Entity<CompanyMembership>().HasKey(x => new { x.PrincipalId, x.CompanyId, x.IsService });
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
    }

    public void Record(string action, Guid? target, string? metadata = null)
    {
        var failed = action.Contains("Failed") || action.Contains("Denied") || action.Contains("Reuse") || action.Contains("LockedOut");
        AuthenticationAuditLogs.Add(new AuthenticationAuditLog
        {
            CompanyId = Request?.Items["CompanyId"] as Guid?,
            ActorUserId = Actor, ActorServiceAccountId = IsService ? Subject : null,
            TargetUserId = target, EventType = action, Outcome = failed ? "Failure" : "Success",
            ReasonCode = failed ? action : null, Metadata = metadata,
            IpAddress = ClientIp, UserAgent = ClientUserAgent,
            SessionId = Guid.TryParse(Request?.User.FindFirst("sid")?.Value, out var sid) ? sid : null,
            CorrelationId = System.Diagnostics.Activity.Current?.TraceId.ToString()
        });
    }

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var changed = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        var invalidate = new HashSet<Guid>();
        foreach (var entry in changed)
        {
            if (entry.Entity is AuthenticationAuditLog)
            {
                if (entry.State == EntityState.Added || entry.State == EntityState.Deleted) continue;
                throw new InvalidOperationException("Authentication audit records are immutable.");
            }
            if (entry.Entity is UserSession addedSession && entry.State == EntityState.Added)
            {
                addedSession.CreatedIpAddress ??= ClientIp;
                addedSession.UserAgent ??= ClientUserAgent;
            }
            var prefix = entry.State == EntityState.Added ? "Created" : "Updated";
            if (entry.Metadata.FindProperty(prefix + "AtUtc") is not null)
                entry.Property(prefix + "AtUtc").CurrentValue = now;
            if (entry.Metadata.FindProperty(prefix + "ByUserId") is not null && (Actor is not null || entry.State == EntityState.Modified))
                entry.Property(prefix + "ByUserId").CurrentValue = Actor;
            if (entry.Entity is User user && entry.Property(nameof(User.SecurityStamp)).IsModified)
                invalidate.Add(user.Id);
            if (entry.Entity is UserSession or RefreshToken) continue;
            var key = string.Join("/", entry.Properties.Where(p => p.Metadata.IsPrimaryKey()).Select(p => p.CurrentValue));
            var fields = string.Join(",", entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name));
            Record(entry.Metadata.ShortName() + entry.State, (entry.Entity as User)?.Id, $"{key} {fields}");
        }
        if (invalidate.Count > 0)
        {
            var sessions = await UserSessions.Where(x => invalidate.Contains(x.UserId) && x.RevokedAtUtc == null).ToListAsync(ct);
            foreach (var session in sessions) session.Revoke(Actor, "SecurityChanged");
            var ids = sessions.Select(s => s.Id).ToArray();
            if (ids.Length > 0)
                foreach (var token in await RefreshTokens.Where(t => ids.Contains(t.UserSessionId) && t.RevokedAtUtc == null).ToListAsync(ct))
                    token.RevokedAtUtc = now;
        }
        return await base.SaveChangesAsync(true, ct);
    }

    private static string? TrimTo(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var clean = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length == 0) return null;
        return clean.Length <= maxLength ? clean : clean[..maxLength];
    }
}
