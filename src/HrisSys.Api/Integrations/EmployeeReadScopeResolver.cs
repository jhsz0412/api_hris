using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

public sealed class EmployeeReadScopeResolver(CurrentAccess access) : IEmployeeReadScopeResolver
{
    public EmployeeReadScope Resolve(string permission = "employees.read")
    {
        if (access.HasGlobal(permission)) return EmployeeReadScope.Global;
        var grants = access.Grants.Where(g => g.Permission == permission).ToArray();
        if (grants.Length == 0) return EmployeeReadScope.None;
        return new EmployeeReadScope(
            false,
            access.EmployeeId,
            grants.Any(g => g.ScopeType == ScopeType.Own),
            grants.Any(g => g.ScopeType == ScopeType.Team),
            grants.Where(g => g.ScopeType == ScopeType.Department && g.DepartmentId.HasValue)
                .Select(g => g.DepartmentId!.Value).Distinct().ToArray());
    }
}
