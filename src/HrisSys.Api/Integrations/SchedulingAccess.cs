using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Organization.Application.Interfaces;
using Scheduling.Application;

namespace HrisSys.Api.Integrations;

internal sealed class SchedulingAccess(CurrentAccess current, ICompanyContext scope) : ISchedulingAccess
{
    public SchedulingActor Require(string permission, bool write)
    {
        if (scope.ReadCompanyIds.Count != 1) throw new ArgumentException("Select exactly one company for Scheduling.");
        if (scope.CompanyId is not Guid company || current.SessionId is null || current.MustChangePassword ||
            !(write ? scope.CanWriteCompany(company) : scope.CanReadCompany(company)) || !HasPermission(company, permission))
            throw new UnauthorizedAccessException();
        return new(company, current.Id, current.EmployeeId, current.HasGlobal(SchedulingPermissions.ChangesForOthers),
            current.HasGlobal(SchedulingPermissions.OverridesManage));
    }

    private bool HasPermission(Guid company, string permission) => current.HasGlobal(permission) ||
        permission is (SchedulingPermissions.MyScheduleRead or SchedulingPermissions.ChangesRead or
            SchedulingPermissions.ChangesManage or SchedulingPermissions.ChangesCancel) && current.Grants.Any(grant =>
            grant.CompanyId == company && grant.Permission == permission && grant.ScopeType == ScopeType.Own);
}
