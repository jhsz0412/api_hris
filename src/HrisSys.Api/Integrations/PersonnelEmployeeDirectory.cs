using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

public sealed class PersonnelEmployeeDirectory(OrganizationDbContext db) : IPersonnelEmployeeDirectory
{
    public async Task ValidateAssignmentAsync(Guid companyId, Guid? departmentId, Guid? positionId, CancellationToken ct)
    {
        if (departmentId.HasValue && !await db.Departments.AnyAsync(x => x.CompanyId == companyId && x.Id == departmentId && x.IsActive, ct))
            throw new ArgumentException("Select an active department in the selected company.");
        if (positionId.HasValue && !await db.Positions.AnyAsync(x => x.CompanyId == companyId && x.Id == positionId && x.IsActive, ct))
            throw new ArgumentException("Select an active position in the selected company.");
    }

    public async Task<(PersonnelReferenceOption[] Departments, PersonnelReferenceOption[] Positions)> AssignmentOptionsAsync(Guid companyId, CancellationToken ct) =>
        (await db.Departments.AsNoTracking().Where(x => x.CompanyId == companyId && x.IsActive).OrderBy(x => x.Name)
            .Select(x => new PersonnelReferenceOption(x.Id, x.Name)).ToArrayAsync(ct),
         await db.Positions.AsNoTracking().Where(x => x.CompanyId == companyId && x.IsActive).OrderBy(x => x.Title)
            .Select(x => new PersonnelReferenceOption(x.Id, x.Title)).ToArrayAsync(ct));

    public Task<PersonnelEmployeeRecord[]> ListAsync(Guid companyId, bool includeArchived, CancellationToken ct) =>
        Query(companyId, includeArchived, null).ToArrayAsync(ct);

    public Task<PersonnelEmployeeRecord[]> FindAsync(Guid companyId, Guid[] employeeIds, CancellationToken ct) =>
        employeeIds.Length == 0
            ? Task.FromResult<PersonnelEmployeeRecord[]>([])
            : Query(companyId, includeArchived: true, employeeIds).ToArrayAsync(ct);

    private IQueryable<PersonnelEmployeeRecord> Query(Guid companyId, bool includeArchived, Guid[]? employeeIds) =>
        (from employee in db.Employees.AsNoTracking()
         join status in db.EmploymentStatuses.AsNoTracking() on new { employee.CompanyId, Id = employee.EmploymentStatusId }
             equals new { status.CompanyId, status.Id }
         select new { employee, status })
            .Where(x => x.employee.CompanyId == companyId && (includeArchived || !x.employee.IsArchived) &&
                (employeeIds == null || employeeIds.Contains(x.employee.Id)))
            .OrderBy(x => x.employee.LastName).ThenBy(x => x.employee.FirstName)
            .ThenBy(x => x.employee.EmployeeNumber)
            .Select(x => new PersonnelEmployeeRecord(x.employee.Id, x.employee.EmployeeNumber,
                x.employee.FirstName + " " + x.employee.LastName, x.employee.IsArchived, x.status.Name));
}
