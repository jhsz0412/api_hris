namespace Identity.Domain.Entities;

public sealed class ServiceAccountPermissionScope
{
    public Guid CompanyId { get; init; } = CompanySecurity.DefaultCompanyId;
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ServiceAccountId { get; private set; }
    public Guid PermissionId { get; private set; }
    public ScopeType ScopeType { get; private set; }
    public Guid? DepartmentId { get; private set; }

    private ServiceAccountPermissionScope() { }

    public ServiceAccountPermissionScope(Guid serviceAccountId, Guid permissionId, ScopeType scopeType, Guid? departmentId)
    {
        if (!IsValid(scopeType, departmentId))
            throw new ArgumentException("Use Department with a department ID or Organization without one.");
        ServiceAccountId = serviceAccountId;
        PermissionId = permissionId;
        ScopeType = scopeType;
        DepartmentId = departmentId;
    }

    public static bool IsValid(ScopeType scope, Guid? departmentId) => scope switch
    {
        ScopeType.Department => departmentId.HasValue && departmentId != Guid.Empty,
        ScopeType.Organization => departmentId is null,
        _ => false
    };
}
