using Approvals.Application;
using Identity.Application.Interfaces;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

internal sealed class ApprovalAccess(CurrentAccess current, ICompanyContext scope) : IApprovalAccess
{
    private readonly Guid correlationId = Guid.NewGuid();

    public ApprovalActor RequireCompany(bool management)
    {
        if (scope.ReadCompanyIds.Count != 1) throw new ArgumentException("Select exactly one company for Approvals.");
        var permission = management ? ApprovalPermissions.Manage : ApprovalPermissions.Read;
        if (scope.CompanyId is not Guid companyId || current.SessionId is null || current.MustChangePassword ||
            !current.HasGlobal(permission) || !(management ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId)))
            throw new UnauthorizedAccessException();
        return new ApprovalActor(companyId, current.Id, current.EmployeeId, correlationId);
    }
}
