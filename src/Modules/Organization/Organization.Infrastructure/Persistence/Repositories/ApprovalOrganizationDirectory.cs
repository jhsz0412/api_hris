using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;

namespace Organization.Infrastructure.Persistence.Repositories;

internal sealed class ApprovalOrganizationDirectory(OrganizationDbContext db, ICompanyContext scope) : IApprovalOrganizationDirectory
{
    public async Task<string> TimeZoneAsync(Guid companyId, CancellationToken ct)
    {
        EnsureCompany(companyId);
        return await db.Companies.Where(x => x.Id == companyId && x.IsActive).Select(x => x.TimeZone).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Company not found.");
    }

    public Task<ApprovalOrganizationEmployment[]> EmploymentsAsync(Guid companyId, DateOnly date, Guid[]? employeeIds, CancellationToken ct)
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
                let primaryDepartment = db.EmployeeAssignments.Where(a => a.CompanyId == companyId && a.EmployeeId == employee.Id &&
                    a.IsPrimary && a.EffectiveFrom <= date && (a.EffectiveTo == null || date <= a.EffectiveTo))
                    .OrderByDescending(a => a.EffectiveFrom).Select(a => (Guid?)a.DepartmentId).FirstOrDefault()
                orderby employee.LastName, employee.FirstName, employee.EmployeeNumber
                select new ApprovalOrganizationEmployment(employee.Id, employee.PersonId, primaryDepartment ?? employee.DepartmentId,
                    employee.EmployeeNumber, employee.FirstName + " " + employee.LastName, eligible)).ToArrayAsync(ct);
    }

    public Task<ApprovalOrganizationDepartment[]> DepartmentsAsync(Guid companyId, Guid[]? departmentIds, CancellationToken ct)
    {
        EnsureCompany(companyId);
        var departments = db.Departments.Where(x => x.CompanyId == companyId && x.IsActive);
        if (departmentIds is not null) departments = departments.Where(x => departmentIds.Contains(x.Id));
        return departments.OrderBy(x => x.Name).ThenBy(x => x.Code)
            .Select(x => new ApprovalOrganizationDepartment(x.Id, x.Code, x.Name)).ToArrayAsync(ct);
    }

    private void EnsureCompany(Guid companyId)
    {
        if (scope.CompanyId != companyId || !scope.CanReadCompany(companyId) && !scope.CanWriteCompany(companyId))
            throw new UnauthorizedAccessException();
    }
}
