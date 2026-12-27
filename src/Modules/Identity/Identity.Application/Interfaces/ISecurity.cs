using Identity.Application.DTOs;
using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string hash, string password);
    void VerifyDummy(string password);
}

public interface ITokenService
{
    ServiceToken Issue(UserSession session);
    ServiceToken IssueService(Guid accountId, Guid credentialId, DateTime expiresUtc);
    string GenerateSecret();
    string Digest(string secret);
}

public sealed class IdentitySettings
{
    public int MinimumPasswordLength { get; set; } = 12;
    public int MaximumPasswordLength { get; set; } = 128;
    public int SessionHours { get; set; } = 12;
    public int RefreshMinutes { get; set; } = 120;
    public int RecentMinutes { get; set; } = 10;
    public int ClientMetadataRetentionDays { get; set; } = 30;
    public bool RequirePrivilegedMfa { get; set; }

    public bool IsValid() =>
        MinimumPasswordLength is >= 8 and <= 128 &&
        MaximumPasswordLength >= MinimumPasswordLength && MaximumPasswordLength <= 128 &&
        SessionHours is >= 1 and <= 168 && RefreshMinutes is >= 1 and <= 1440 &&
        RecentMinutes is >= 1 and <= 60 &&
        ClientMetadataRetentionDays is >= 1 and <= 365;
}

public sealed class CurrentAccess
{
    public Guid? CompanyId { get; set; }
    public bool GroupRead { get; set; }
    public bool GroupWrite { get; set; }
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public Guid? EmployeeId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? SessionId { get; set; }
    public string[] Roles { get; set; } = [];
    public bool MustChangePassword { get; set; }
    public IReadOnlyList<Grant> Grants { get; set; } = [];
    public DateTime AuthenticatedAtUtc { get; set; }
    public const string HttpContextKey = "Identity.CurrentAccess";
    public bool HasGlobal(string code) => Grants.Any(g => g.Permission == code && g.ScopeType == ScopeType.Organization);

    public Task<Guid[]?> UserFilterAsync(IEmployeeDirectory employees, CancellationToken ct) =>
        UserFilterAsync("identity.users.read", employees, ct);

    public async Task<Guid[]?> UserFilterAsync(string code, IEmployeeDirectory employees, CancellationToken ct)
    {
        if (HasGlobal(code)) return null;
        var allowed = Grants.Where(g => g.Permission == code).ToList();
        var own = allowed.Any(g => g.ScopeType == ScopeType.Own) ? EmployeeId : null;
        var team = allowed.Any(g => g.ScopeType == ScopeType.Team) ? EmployeeId : null;
        var departments = allowed.Where(g => g.ScopeType == ScopeType.Department && g.DepartmentId.HasValue)
            .Select(g => g.DepartmentId!.Value).Distinct().ToArray();
        if (own == null && team == null && departments.Length == 0) return [];
        return await employees.MatchingEmployeesAsync(own, team, departments, ct);
    }
}
