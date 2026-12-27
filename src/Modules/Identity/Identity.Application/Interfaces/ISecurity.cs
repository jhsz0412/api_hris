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
    public Guid? DefaultCompanyId { get; set; }
    public Guid[] SelectedCompanyIds { get; set; } = [];
    public bool GroupRead { get; set; }
    public bool GroupWrite { get; set; }
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public Guid? EmployeeId { get; set; }
    public Dictionary<Guid, Guid> EmployeeByCompany { get; set; } = [];
    public Guid? DepartmentId { get; set; }
    public Guid? SessionId { get; set; }
    public string[] Roles { get; set; } = [];
    public bool MustChangePassword { get; set; }
    public IReadOnlyList<Grant> Grants { get; set; } = [];
    public DateTime AuthenticatedAtUtc { get; set; }
    public const string HttpContextKey = "Identity.CurrentAccess";
    public bool HasGlobal(string code) => SelectedCompanyIds.Length == 0
        ? Grants.Any(g => g.Permission == code && g.ScopeType == ScopeType.Organization)
        : SelectedCompanyIds.All(company => Grants.Any(g => g.CompanyId == company && g.Permission == code && g.ScopeType == ScopeType.Organization));
    public bool HasPermissionForEverySelectedCompany(string code) => SelectedCompanyIds.Length > 0 &&
        SelectedCompanyIds.All(company => Grants.Any(g => g.CompanyId == company && g.Permission == code));

    public Task<Guid[]?> UserFilterAsync(IEmployeeDirectory employees, CancellationToken ct) =>
        UserFilterAsync("identity.users.read", employees, ct);

    public async Task<Guid[]?> UserFilterAsync(string code, IEmployeeDirectory employees, CancellationToken ct)
    {
        if (HasGlobal(code)) return null;
        var allowed = Grants.Where(g => g.Permission == code).ToList();
        var ownCompanies = allowed.Where(g => g.ScopeType == ScopeType.Own).Select(g => g.CompanyId).ToHashSet();
        var teamCompanies = allowed.Where(g => g.ScopeType == ScopeType.Team).Select(g => g.CompanyId).ToHashSet();
        var own = EmployeeByCompany.Where(pair => ownCompanies.Contains(pair.Key)).Select(pair => pair.Value).ToArray();
        var team = EmployeeByCompany.Where(pair => teamCompanies.Contains(pair.Key)).Select(pair => pair.Value).ToArray();
        var departments = allowed.Where(g => g.ScopeType == ScopeType.Department && g.DepartmentId.HasValue)
            .Select(g => g.DepartmentId!.Value).Distinct().ToArray();
        if (own.Length == 0 && team.Length == 0 && departments.Length == 0) return [];
        return await employees.MatchingEmployeesAsync(own, team, departments, ct);
    }
}
