using Approvals.Application;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

internal sealed class ApprovalAccess(CurrentAccess current, ICompanyContext scope) : IApprovalAccess, IApprovalExecutionAccess, IApprovalInboxAccess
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
        var decide = HasEmploymentGrant(actor.CompanyId, ApprovalPermissions.Decide);
        var cancelOwn = grants.Any(grant => grant.Permission == ApprovalPermissions.Cancel && grant.ScopeType == ScopeType.Own);
        var cancelAny = grants.Any(grant => grant.Permission == ApprovalPermissions.Cancel && grant.ScopeType == ScopeType.Organization);
        return new ApprovalExecutionActor(actor, decide, cancelOwn, cancelAny);
    }

    public ApprovalInboxEmployment[] ReadEmployments(bool singleCompany = false)
    {
        if (singleCompany && scope.ReadCompanyIds.Count != 1)
            throw new ArgumentException("Select one company to read this approval request.");
        if (current.SessionId is null || current.MustChangePassword || scope.ReadCompanyIds.Count == 0 ||
            scope.ReadCompanyIds.Any(company => !scope.CanReadCompany(company) || !HasEmploymentGrant(company, ApprovalPermissions.InboxRead)))
            throw new UnauthorizedAccessException();

        return scope.ReadCompanyIds.Where(current.EmployeeByCompany.ContainsKey)
            .Select(company => new ApprovalInboxEmployment(company, current.EmployeeByCompany[company],
                HasEmploymentGrant(company, ApprovalPermissions.Decide))).ToArray();
    }

    private bool HasEmploymentGrant(Guid company, string permission) =>
        current.Grants.Any(grant => grant.CompanyId == company && grant.Permission == permission &&
            grant.ScopeType is ScopeType.Own or ScopeType.Organization);

    private ApprovalActor RequireActor(bool write)
    {
        if (scope.ReadCompanyIds.Count != 1) throw new ArgumentException("Select exactly one company for Approvals.");
        if (scope.CompanyId is not Guid companyId || current.SessionId is null || current.MustChangePassword ||
            !(write ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId)))
            throw new UnauthorizedAccessException();
        return new ApprovalActor(companyId, current.Id, current.EmployeeId, correlationId);
    }
}
