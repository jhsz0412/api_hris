using HrisSys.Api.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

internal sealed class PersonnelAccess(CurrentAccess current, CompanyAccess scope) : IPersonnelAccess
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

    public Guid[] RequireReadCompanies(string permission, bool allowGroupCrossCompany)
    {
        if (current.SessionId is null || current.MustChangePassword)
            throw new UnauthorizedAccessException();
        if (allowGroupCrossCompany)
        {
            if (!current.GroupRead)
                throw new UnauthorizedAccessException();
            var ids = scope.ReadCompanyIds.Where(id => scope.CanReadCompany(id) && HasPermission(id, permission)).ToArray();
            if (ids.Length == 0)
                throw new UnauthorizedAccessException();
            return ids;
        }
        return [RequireCompany(permission, write: false).CompanyId];
    }

    public void RequireTargetCompany(Guid targetCompanyId, string permission, bool write)
    {
        if (current.SessionId is null || current.MustChangePassword ||
            !(write ? scope.CanWriteCompany(targetCompanyId) : scope.CanReadCompany(targetCompanyId)) ||
            !scope.HasCompanyGrant(targetCompanyId, permission))
            throw new UnauthorizedAccessException();
    }

    public Guid[] AuthorizedCompanyIds(string permission, bool write)
    {
        if (current.SessionId is null || current.MustChangePassword) return [];
        return scope.GrantedCompanyIds(permission)
            .Where(companyId => write ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId))
            .ToArray();
    }

    private bool HasPermission(Guid companyId, string permission) =>
        current.Grants.Any(grant => grant.CompanyId == companyId && grant.Permission == permission &&
            grant.ScopeType == ScopeType.Organization);
}
