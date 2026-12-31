using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Leave.Application;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

internal sealed class LeaveAccess(CurrentAccess current, ICompanyContext scope) : ILeaveAccess
{
    public LeaveActor RequireCompany(string permission, bool write)
    {
        if (scope.ReadCompanyIds.Count != 1) throw new ArgumentException("Select exactly one company for Leave.");
        if (scope.CompanyId is not Guid companyId || current.SessionId is null || current.MustChangePassword ||
            !(write ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId)) ||
            !HasPermission(permission, companyId))
            throw new UnauthorizedAccessException();
        return new LeaveActor(companyId, current.Id, current.EmployeeId, current.HasGlobal(LeavePermissions.ApplyForOthers),
            current.HasGlobal(LeavePermissions.AdministrationSensitive), current.HasGlobal(LeavePermissions.AdministrationCancel),
            current.HasGlobal(LeavePermissions.BalancesManage));
    }

    private bool HasPermission(string permission, Guid companyId) =>
        current.HasGlobal(permission) || permission is (LeavePermissions.BalancesRead or LeavePermissions.ApplicationsRead
            or LeavePermissions.ApplicationsManage or LeavePermissions.ApplicationsCancel) &&
        current.Grants.Any(grant => grant.CompanyId == companyId && grant.Permission == permission &&
            grant.ScopeType == ScopeType.Own);
}
