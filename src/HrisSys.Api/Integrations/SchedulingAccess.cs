using Identity.Application.Interfaces;
using Organization.Application.Interfaces;
using Scheduling.Application;

namespace HrisSys.Api.Integrations;

internal sealed class SchedulingAccess(CurrentAccess current, ICompanyContext scope) : ISchedulingAccess
{
    public SchedulingActor Require(string permission, bool write)
    {
        if (scope.ReadCompanyIds.Count != 1) throw new ArgumentException("Select exactly one company for Scheduling.");
        if (scope.CompanyId is not Guid company || current.SessionId is null || current.MustChangePassword ||
            !(write ? scope.CanWriteCompany(company) : scope.CanReadCompany(company)) || !current.HasGlobal(permission))
            throw new UnauthorizedAccessException();
        return new(company, current.Id, current.EmployeeId);
    }
}
