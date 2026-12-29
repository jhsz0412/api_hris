using HrisSys.Api.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Organization.Application.Interfaces;
using Performance.Application;
using Performance.Domain;
using Performance.Infrastructure;

namespace HrisSys.Api.Integrations;

internal sealed class PerformanceAccess(CurrentAccess current, CompanyAccess scope) : IPerformanceAccess
{
    public PerformanceActor Require(string permission, bool write)
    {
        if (current.SessionId is null || current.MustChangePassword || scope.CompanyId is not Guid company ||
            scope.ReadCompanyIds.Count != 1 || !(write ? scope.CanWriteCompany(company) : scope.CanReadCompany(company)))
            throw new UnauthorizedAccessException();
        var employee = current.EmployeeByCompany.TryGetValue(company, out var id) ? (Guid?)id : null;
        var grants = current.Grants.Where(x => x.CompanyId == company && x.Permission == permission).ToArray();
        var companyWide = grants.Any(x => x.ScopeType == ScopeType.Organization);
        if (permission == PerformancePermissions.Own)
        {
            if (!employee.HasValue || !grants.Any(x => x.ScopeType is ScopeType.Organization or ScopeType.Own))
                throw new UnauthorizedAccessException();
            return new(company, current.Id, employee, false);
        }
        if (!companyWide && (permission is not (PerformancePermissions.EvaluationsRead or PerformancePermissions.PlansRead or PerformancePermissions.PlansManage) ||
            !employee.HasValue || !grants.Any(x => x.ScopeType == ScopeType.Team)))
            throw new UnauthorizedAccessException();
        return new(company, current.Id, employee, companyWide);
    }
}

internal sealed class PerformanceDirectory(ICompanyContext context, IOrganizationRepository organization,
    IApprovalOrganizationDirectory dates, TimeProvider clock) : IPerformanceDirectory
{
    public async Task<PerformanceApplicability> ApplicabilityAsync(Guid companyId, CancellationToken ct)
    {
        RequireCompany(companyId);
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

    public async Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct)
    {
        RequireCompany(companyId);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await dates.TimeZoneAsync(companyId, ct));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    public async Task<PerformanceEmployment[]> EmploymentsAsync(Guid companyId, DateOnly today, CancellationToken ct)
    {
        RequireCompany(companyId);
        var departments = (await organization.DepartmentsAsync(ct)).ToDictionary(x => x.Id, x => x.Name);
        var positions = (await organization.PositionsListAsync(ct)).ToDictionary(x => x.Id, x => x.Title);
        var employmentTypes = (await organization.EmploymentTypesListAsync(ct)).ToDictionary(x => x.Id);
        var eligibleStatuses = (await organization.EmploymentStatusesListAsync(ct)).Where(x => x.AllowsAccess).Select(x => x.Id).ToHashSet();
        return (await organization.EmployeesReadAsync(true, false, EmployeeReadScope.Global, EmployeeReadScope.None, ct))
            .Where(x => x.CompanyId == companyId)
            .Select(x => new PerformanceEmployment(new EvaluationEmploymentSnapshot(x.Id, x.EmployeeNumber, $"{x.FirstName} {x.LastName}",
                    x.DepartmentId, departments.GetValueOrDefault(x.DepartmentId, ""), x.PositionId, positions.GetValueOrDefault(x.PositionId, ""),
                    x.EmploymentTypeId, employmentTypes.GetValueOrDefault(x.EmploymentTypeId)?.Name ?? ""),
                x.PersonId, x.ReportsToEmployeeId, x.CurrentEmploymentStartDate, x.SeparationDate,
                !x.IsArchived && x.CurrentEmploymentStartDate <= today && x.SeparationDate.GetValueOrDefault(DateOnly.MaxValue) >= today &&
                eligibleStatuses.Contains(x.EmploymentStatusId), employmentTypes.GetValueOrDefault(x.EmploymentTypeId)?.Code == "PROBATIONARY")).ToArray();
    }

    private void RequireCompany(Guid company)
    {
        if (context.CompanyId != company || context.ReadCompanyIds.Count != 1)
            throw new UnauthorizedAccessException();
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
