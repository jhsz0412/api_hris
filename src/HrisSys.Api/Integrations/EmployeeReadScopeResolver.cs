using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

public sealed class EmployeeReadScopeResolver(CurrentAccess access) : IEmployeeReadScopeResolver
{
    public Guid? CallerEmployeeId => access.EmployeeId;

    public EmployeeReadScope Resolve(string permission = "employees.read")
    {
        if (access.HasGlobal(permission)) return EmployeeReadScope.Global;
        var grants = access.Grants.Where(g => g.Permission == permission).ToArray();
        if (grants.Length == 0) return EmployeeReadScope.None;
        var ownCompanies = grants.Where(g => g.ScopeType == ScopeType.Own).Select(g => g.CompanyId).ToHashSet();
        var teamCompanies = grants.Where(g => g.ScopeType == ScopeType.Team).Select(g => g.CompanyId).ToHashSet();
        return new EmployeeReadScope(
            false,
            access.EmployeeId,
            grants.Any(g => g.ScopeType == ScopeType.Own),
            grants.Any(g => g.ScopeType == ScopeType.Team),
            grants.Where(g => g.ScopeType == ScopeType.Department && g.DepartmentId.HasValue)
                .Select(g => g.DepartmentId!.Value).Distinct().ToArray())
        {
            OwnEmployeeIds = access.EmployeeByCompany.Where(pair => ownCompanies.Contains(pair.Key)).Select(pair => pair.Value).ToArray(),
            TeamEmployeeIds = access.EmployeeByCompany.Where(pair => teamCompanies.Contains(pair.Key)).Select(pair => pair.Value).ToArray(),
        };
    }
}
