using HrisSys.Api.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class RecruitmentAccess(CurrentAccess current, CompanyAccess scope) : IRecruitmentAccess
{
    public RecruitmentActor RequireCompany(string permission, bool write)
    {
        if (current.SessionId is null || current.MustChangePassword || scope.CompanyId is not Guid companyId ||
            !(write ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId)) ||
            !current.Grants.Any(grant => grant.CompanyId == companyId && grant.Permission == permission &&
                grant.ScopeType == ScopeType.Organization))
            throw new UnauthorizedAccessException();
        if (scope.ReadCompanyIds.Count != 1) throw new ArgumentException("Select one company for Recruitment.");
        return new RecruitmentActor(companyId, current.Id, current.EmployeeByCompany.TryGetValue(companyId, out var employeeId) ? employeeId : null);
    }
}
