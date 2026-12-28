using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

public sealed class PersonnelEmployeeDirectory(OrganizationDbContext db) : IPersonnelEmployeeDirectory
{
    public Task<PersonnelEmployeeRecord[]> ListAsync(Guid companyId, bool includeArchived, CancellationToken ct) =>
        Query(companyId, includeArchived, null).ToArrayAsync(ct);

    public Task<PersonnelEmployeeRecord[]> FindAsync(Guid companyId, Guid[] employeeIds, CancellationToken ct) =>
        employeeIds.Length == 0
            ? Task.FromResult<PersonnelEmployeeRecord[]>([])
            : Query(companyId, includeArchived: true, employeeIds).ToArrayAsync(ct);

    private IQueryable<PersonnelEmployeeRecord> Query(Guid companyId, bool includeArchived, Guid[]? employeeIds) =>
        db.Employees.AsNoTracking()
            .Where(employee => employee.CompanyId == companyId && (includeArchived || !employee.IsArchived) &&
                (employeeIds == null || employeeIds.Contains(employee.Id)))
            .OrderBy(employee => employee.LastName).ThenBy(employee => employee.FirstName)
            .ThenBy(employee => employee.EmployeeNumber)
            .Select(employee => new PersonnelEmployeeRecord(employee.Id, employee.EmployeeNumber,
                employee.FirstName + " " + employee.LastName, employee.IsArchived));
}
