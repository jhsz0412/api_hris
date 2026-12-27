using Approvals.Application;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

internal sealed class ApprovalAccess(CurrentAccess current, ICompanyContext scope) : IApprovalAccess, IApprovalExecutionAccess
{
    private readonly Guid correlationId = Guid.NewGuid();

    public ApprovalActor RequireCompany(bool management)
    {
        var actor = RequireActor(management);
        var permission = management ? ApprovalPermissions.Manage : ApprovalPermissions.Read;
        if (!current.HasGlobal(permission)) throw new UnauthorizedAccessException();
        return actor;
    }

    ApprovalExecutionActor IApprovalExecutionAccess.RequireCompany(bool write)
    {
        var actor = RequireActor(write);
        var grants = current.Grants.Where(grant => grant.CompanyId == actor.CompanyId).ToArray();
        var decide = grants.Any(grant => grant.Permission == ApprovalPermissions.Decide &&
            grant.ScopeType is ScopeType.Own or ScopeType.Organization);
        var cancelOwn = grants.Any(grant => grant.Permission == ApprovalPermissions.Cancel && grant.ScopeType == ScopeType.Own);
        var cancelAny = grants.Any(grant => grant.Permission == ApprovalPermissions.Cancel && grant.ScopeType == ScopeType.Organization);
        return new ApprovalExecutionActor(actor, decide, cancelOwn, cancelAny);
    }

    private ApprovalActor RequireActor(bool write)
    {
        if (scope.ReadCompanyIds.Count != 1) throw new ArgumentException("Select exactly one company for Approvals.");
        if (scope.CompanyId is not Guid companyId || current.SessionId is null || current.MustChangePassword ||
            !(write ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId)))
            throw new UnauthorizedAccessException();
        return new ApprovalActor(companyId, current.Id, current.EmployeeId, correlationId);
    }
}
