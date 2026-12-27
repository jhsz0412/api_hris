namespace Identity.Domain.Entities;

public enum ScopeType { Own = 1, Team, Department, Organization }

public sealed class RolePermission
{
    public Guid RoleId { get; init; }
    public Guid PermissionId { get; init; }
}

public sealed class UserRole
{
    public Guid CompanyId { get; init; } = CompanySecurity.DefaultCompanyId;
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserId { get; init; }
    public Guid RoleId { get; init; }
    public Role Role { get; init; } = null!;
    public DateTime AssignedAtUtc { get; init; } = DateTime.UtcNow;
    public Guid? AssignedByUserId { get; init; }
    public List<UserRoleScope> Scopes { get; } = [];
}

public sealed class UserRoleScope
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserRoleId { get; init; }
    public ScopeType ScopeType { get; init; }
    public Guid? DepartmentId { get; init; }
    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
    public Guid? CreatedByUserId { get; init; }
}
