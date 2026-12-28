using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Organization.Application.Interfaces;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

internal sealed class PersonnelAccess(CurrentAccess current, ICompanyContext scope) : IPersonnelAccess
{
    public PersonnelActor RequireCompany(string permission, bool write)
    {
        if (scope.ReadCompanyIds.Count != 1)
            throw new ArgumentException("Select exactly one company for Personnel Management.");
        if (scope.CompanyId is not Guid companyId || current.SessionId is null || current.MustChangePassword ||
            !(write ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId)) ||
            !HasPermission(companyId, permission))
            throw new UnauthorizedAccessException();
        return new PersonnelActor(companyId, current.Id);
    }

    private bool HasPermission(Guid companyId, string permission) =>
        current.Grants.Any(grant => grant.CompanyId == companyId && grant.Permission == permission &&
            grant.ScopeType == ScopeType.Organization);
}
