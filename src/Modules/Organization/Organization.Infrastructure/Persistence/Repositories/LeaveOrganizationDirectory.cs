using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;

namespace Organization.Infrastructure.Persistence.Repositories;

internal sealed class LeaveOrganizationDirectory(OrganizationDbContext db, ICompanyContext scope) : ILeaveOrganizationDirectory
{
    public async Task<string> TimeZoneAsync(Guid companyId, CancellationToken ct)
    {
        EnsureCompany(companyId);
        return await db.Companies.Where(x => x.Id == companyId && x.IsActive).Select(x => x.TimeZone).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Company not found.");
    }

    public Task<LeaveOrganizationEmploymentType[]> EmploymentTypesAsync(Guid companyId, CancellationToken ct)
    {
        EnsureCompany(companyId);
        return db.EmploymentTypes.Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new LeaveOrganizationEmploymentType(x.Id, x.Code, x.Name, x.IsActive)).ToArrayAsync(ct);
    }

    public Task<string[]> JobClassificationsAsync(Guid companyId, CancellationToken ct)
    {
        EnsureCompany(companyId);
        return db.Positions.Where(p => p.CompanyId == companyId && p.JobClassification != null)
            .Select(p => p.JobClassification!).Distinct().OrderBy(x => x).ToArrayAsync(ct);
    }

    public Task<LeaveOrganizationEmployment[]> EmploymentsAsync(Guid companyId, DateOnly date, Guid[]? employeeIds,
        CancellationToken ct)
    {
        EnsureCompany(companyId);
        var employees = db.Employees.Where(e => e.CompanyId == companyId);
        if (employeeIds is not null) employees = employees.Where(e => employeeIds.Contains(e.Id));
        return (from employee in employees
                join status in db.EmploymentStatuses on new { employee.CompanyId, Id = employee.EmploymentStatusId }
                    equals new { status.CompanyId, status.Id }
                let eligible = !employee.IsArchived && status.AllowsAccess && employee.CurrentEmploymentStartDate <= date &&
                    (employee.SeparationDate == null || employee.SeparationDate >= date)
                where employeeIds != null || eligible
                let primary = db.EmployeeAssignments.Where(a => a.CompanyId == companyId && a.EmployeeId == employee.Id &&
                    a.IsPrimary && a.EffectiveFrom <= date && (a.EffectiveTo == null || date <= a.EffectiveTo))
                    .OrderByDescending(a => a.EffectiveFrom).ThenBy(a => a.Id).FirstOrDefault()
                let classification = db.Positions.Where(p => p.CompanyId == companyId &&
                    p.Id == (primary != null ? primary.PositionId : employee.PositionId)).Select(p => p.JobClassification).FirstOrDefault()
                orderby employee.LastName, employee.FirstName, employee.EmployeeNumber
                select new LeaveOrganizationEmployment(employee.Id, employee.PersonId, primary != null ? primary.DepartmentId : employee.DepartmentId,
                    employee.EmploymentTypeId, employee.EmployeeNumber,
                    employee.FirstName + " " + employee.LastName, eligible, employee.CurrentEmploymentStartDate, classification)).ToArrayAsync(ct);
    }

    private void EnsureCompany(Guid companyId)
    {
        if (scope.CompanyId != companyId || !scope.CanReadCompany(companyId) && !scope.CanWriteCompany(companyId))
            throw new UnauthorizedAccessException();
    }
}
