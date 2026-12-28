using EmployeeRelations.Application;
using HrisSys.Api.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace HrisSys.Api.Integrations;

internal sealed class EmployeeRelationsAccess(CurrentAccess current, CompanyAccess scope) : IEmployeeRelationsAccess
{
    public EmployeeRelationsActor RequireCompany(string permission, bool write)
    {
        if (scope.ReadCompanyIds.Count != 1)
            throw new ArgumentException("Select exactly one company for Employee Relations.");
        if (scope.CompanyId is not Guid companyId || current.SessionId is null || current.MustChangePassword ||
            !(write ? scope.CanWriteCompany(companyId) : scope.CanReadCompany(companyId)) ||
            !current.Grants.Any(grant => grant.CompanyId == companyId && grant.Permission == permission &&
                grant.ScopeType == ScopeType.Organization))
            throw new UnauthorizedAccessException();
        var employeeId = current.EmployeeByCompany.TryGetValue(companyId, out var employmentId)
            ? employmentId
            : current.EmployeeId;
        return new EmployeeRelationsActor(companyId, current.Id, employeeId);
    }
}
