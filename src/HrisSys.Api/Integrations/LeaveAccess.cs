using Identity.Application.Interfaces;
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
            !current.HasGlobal(permission))
            throw new UnauthorizedAccessException();
        return new LeaveActor(companyId, current.Id);
    }
}
