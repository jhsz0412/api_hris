using Identity.Application.Interfaces;
using Organization.Application.Interfaces;
using Timekeeping.Application;

namespace HrisSys.Api.Integrations;

internal sealed class TimekeepingAccess(CurrentAccess current, ICompanyContext scope) : ITimekeepingAccess
{
    public TimekeepingActor RequireAttendanceRead()
    {
        if (scope.ReadCompanyIds.Count != 1) throw new ArgumentException("Select exactly one company for Timekeeping.");
        if (scope.CompanyId is not Guid company || current.SessionId is null || current.MustChangePassword ||
            !scope.CanReadCompany(company) || !HasPermission(company, TimekeepingPermissions.AttendanceRead))
            throw new UnauthorizedAccessException();
        return new(company, current.Id, current.EmployeeId);
    }

    private bool HasPermission(Guid company, string permission) => current.HasGlobal(permission) ||
        current.Grants.Any(grant => grant.CompanyId == company && grant.Permission == permission);
}
