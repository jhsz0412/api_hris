using System.ComponentModel.DataAnnotations;
using Identity.Domain.Entities;

namespace Identity.Application.DTOs;

public sealed record LoginRequest(
    [Required, MaxLength(100)] string Username,
    [Required, MaxLength(256)] string Password, [MaxLength(100)] string? DeviceLabel = null);

public sealed record CreateUserRequest(
    [Required, MaxLength(100)] string Username,
    [MaxLength(128)] string? Password = null,
    Guid? EmployeeId = null, [EmailAddress, MaxLength(254)] string? Email = null, bool MustChangePassword = false, bool Invite = false);

public sealed record AccountRequest(Guid? EmployeeId, [EmailAddress, MaxLength(254)] string? Email,
    [Required] bool? MustChangePassword, [Required] byte[] RowVersion);

public sealed record PasswordRequest(
    [Required, MaxLength(256)] string CurrentPassword,
    [Required, MaxLength(128)] string NewPassword);

public sealed record NameRequest([Required, MaxLength(64)] string Name, [MaxLength(500)] string? Description = null);
public sealed record AssignmentRequest([Required, MaxLength(200)] Guid[] Ids, byte[]? RowVersion = null);
public sealed record StatusRequest([Required] bool? IsActive, [MaxLength(500)] string? Reason = null, byte[]? RowVersion = null);
public sealed record EditRoleRequest([Required, MaxLength(64)] string Name, [MaxLength(500)] string? Description,
    [Required] bool? IsActive, [Required] byte[] RowVersion);
public sealed record CreatePermissionRequest(
    [Required, MaxLength(64)] string Code,
    [Required, MaxLength(128)] string Name,
    [Required, MaxLength(64)] string Module,
    [MaxLength(500)] string? Description = null,
    bool IsActive = true);
public sealed record UpdatePermissionRequest(
    [Required, MaxLength(128)] string Name,
    [Required, MaxLength(64)] string Module,
    [MaxLength(500)] string? Description,
    [Required] bool? IsActive,
    [Required] byte[] RowVersion);
public sealed record PermissionResponse(Guid Id, string Code, string Name, string Module, string? Description,
    bool IsActive, bool IsSystem, byte[] RowVersion);
public sealed record RoleResponse(Guid Id, string Name, Guid[] PermissionIds, string? Description,
    bool IsActive, bool IsSystemRole, byte[] RowVersion);
public sealed record UserResponse(Guid Id, string Username, bool IsActive, Guid[] RoleIds,
    Guid? EmployeeId, string? Email, bool MustChangePassword, DateTime? LockoutEndAtUtc, byte[] RowVersion)
{
    public RoleGrantRequest[] Assignments { get; init; } = [];
}

public sealed record AccountVersionRequest([Required] byte[] RowVersion);
public sealed record ScopeRequest(ScopeType ScopeType, Guid? DepartmentId = null);
public sealed record RoleGrantRequest(Guid RoleId, [Required, MinLength(1), MaxLength(100)] ScopeRequest[] Scopes);
public sealed record UserRolesRequest([Required, MaxLength(100)] RoleGrantRequest[] Assignments, byte[]? RowVersion = null);
public sealed record Grant(string Permission, ScopeType ScopeType, Guid? DepartmentId)
{
    public Guid CompanyId { get; init; } = CompanySecurity.DefaultCompanyId;
}

public sealed record Profile(Guid Id, string Username, string[] Roles, string[] Permissions,
    bool MustChangePassword, Guid? EmployeeId, Guid? DepartmentId)
{
    public Guid? DefaultCompanyId { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<Grant> Grants { get; init; } = [];

    public static Profile From(User user, Guid? departmentId = null)
    {
        var assignments = user.Assignments.Where(a => a.Role.IsActive && a.Role.CompanyId == a.CompanyId && a.Scopes.Count > 0).ToList();
        var restricted = user.Credential?.MustChangePassword == true;
        var grants = restricted
            ? []
            : (from assignment in assignments
               from permission in assignment.Role.Permissions
               where permission.IsActive
               from scope in assignment.Scopes
               where Enum.IsDefined(scope.ScopeType) &&
                   (scope.ScopeType != ScopeType.Department || scope.DepartmentId.HasValue)
               select new Grant(permission.Code, scope.ScopeType, scope.DepartmentId) { CompanyId = assignment.CompanyId })
              .Distinct().ToArray();
        return new(user.Id, user.Username,
            restricted ? [] : assignments.Select(a => a.Role.Name).Distinct().Order().ToArray(),
            grants.Select(g => g.Permission).Distinct().Order().ToArray(), restricted, user.EmployeeId, departmentId)
            { Grants = grants };
    }
}

public sealed record ServiceToken(string AccessToken, DateTime ExpiresUtc);
public sealed record LoginResponse(string? AccessToken, DateTime? ExpiresUtc, Profile? User,
    string? ChallengeToken = null, bool RequiresEnrollment = false)
{
    [System.Text.Json.Serialization.JsonIgnore] public string? RefreshSecret { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public DateTime RefreshExpiresUtc { get; init; }
    public static LoginResponse Challenge(string token, bool requiresEnrollment) => new(null, null, null, token, requiresEnrollment);
}

public sealed record PageQuery([Range(1, 1000000)] int Page = 1, [Range(1, 100)] int PageSize = 50, [MaxLength(100)] string? Search = null)
{
    public int Offset => (Page - 1) * PageSize;
}
public sealed record PageResult<T>(T[] Items, int Total);
public sealed record SessionInfo(Guid Id, DateTime AuthenticatedAtUtc, DateTime LastActivityAtUtc, DateTime AbsoluteExpiresAtUtc,
    string AuthenticationMethod, DateTime? MfaSatisfiedAtUtc, string? DeviceLabel, DateTime? RevokedAtUtc);
public sealed record AuditInfo(Guid Id, DateTime OccurredAtUtc, string EventType, string Outcome,
    Guid? ActorUserId, Guid? ActorServiceAccountId, Guid? TargetUserId, Guid? SessionId, string? CorrelationId, string? ReasonCode, string? Metadata);
