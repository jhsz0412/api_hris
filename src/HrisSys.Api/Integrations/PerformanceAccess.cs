using HrisSys.Api.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Organization.Application.Interfaces;
using Performance.Application;
using Performance.Infrastructure;

namespace HrisSys.Api.Integrations;

internal sealed class PerformanceAccess(CurrentAccess current, CompanyAccess scope) : IPerformanceAccess
{
    public PerformanceActor Require(string permission, bool write)
    {
        if (current.SessionId is null || current.MustChangePassword || scope.CompanyId is not Guid company ||
            scope.ReadCompanyIds.Count != 1 || !(write ? scope.CanWriteCompany(company) : scope.CanReadCompany(company)) ||
            !current.Grants.Any(x => x.CompanyId == company && x.Permission == permission && x.ScopeType == ScopeType.Organization))
            throw new UnauthorizedAccessException();
        return new(company, current.Id, current.EmployeeByCompany.TryGetValue(company, out var employee) ? employee : null);
    }
}

internal sealed class PerformanceDirectory(ICompanyContext context, IOrganizationRepository organization) : IPerformanceDirectory
{
    public async Task<PerformanceApplicability> ApplicabilityAsync(Guid companyId, CancellationToken ct)
    {
        if (context.CompanyId != companyId || context.ReadCompanyIds.Count != 1)
            throw new UnauthorizedAccessException();
        var departments = (await organization.DepartmentsAsync(ct)).Where(x => x.IsActive)
            .Select(x => new PerformanceChoice(x.Id, x.Name)).ToArray();
        var positions = (await organization.PositionsListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new PerformanceChoice(x.Id, x.Title)).ToArray();
        var employment = (await organization.EmploymentTypesListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new PerformanceChoice(x.Id, x.Name)).ToArray();
        var assignments = (await organization.DepartmentPositionsAsync(null, null, ct)).Where(x => x.IsActive)
            .Select(x => new PerformancePositionAssignment(x.DepartmentId, x.PositionId)).ToArray();
        return new(departments, positions, employment, assignments);
    }
}

internal sealed class PerformanceDesignTimeFactory : IDesignTimeDbContextFactory<PerformanceDbContext>
{
    public PerformanceDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<PerformanceDbContext>();
        PerformanceDbContext.Configure(builder);
        return new(builder.Options);
    }
}
