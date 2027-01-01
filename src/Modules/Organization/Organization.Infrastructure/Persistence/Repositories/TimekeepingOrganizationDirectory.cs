using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;

namespace Organization.Infrastructure.Persistence.Repositories;

public sealed class TimekeepingOrganizationDirectory(OrganizationDbContext db, ICompanyContext? scope = null)
    : ITimekeepingOrganizationDirectory
{
    public async Task<string> TimeZoneAsync(Guid companyId, CancellationToken ct) =>
        (await CompanyAsync(companyId, ct)).TimeZoneId;

    public async Task<TimekeepingOrganizationCompany> CompanyAsync(Guid companyId, CancellationToken ct)
    {
        EnsureCompany(companyId);
        return await db.Companies.IgnoreQueryFilters()
                   .Where(x => x.Id == companyId && x.IsActive)
                   .Select(x => new TimekeepingOrganizationCompany(x.DisplayName, x.TimeZone)).SingleOrDefaultAsync(ct)
               ?? throw new KeyNotFoundException("Company not found.");
    }

    public async Task<Dictionary<string, Guid>> ResolveBiometricEmployeesAsync(Guid companyId,
        string[] biometricsIds, CancellationToken ct)
    {
        EnsureCompany(companyId);
        var ids = biometricsIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return new Dictionary<string, Guid>(StringComparer.Ordinal);
        var rows = await db.Employees.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.CompanyId == companyId && e.BiometricsId != null && ids.Contains(e.BiometricsId))
            .Select(e => new { e.Id, e.BiometricsId })
            .ToListAsync(ct);
        return rows.Where(row => row.BiometricsId is not null)
            .ToDictionary(row => row.BiometricsId!, row => row.Id, StringComparer.Ordinal);
    }

    public async Task<Guid[]> VisibleEmployeeIdsAsync(Guid companyId, EmployeeReadScope readScope,
        CancellationToken ct)
    {
        EnsureCompany(companyId);
        var query = OrganizationRepository.ApplyEmployeeReadScope(
            db.Employees.IgnoreQueryFilters().AsNoTracking().Where(e => e.CompanyId == companyId), readScope);
        return await query.Select(e => e.Id).ToArrayAsync(ct);
    }

    public async Task<TimekeepingOrganizationEmployee[]> VisibleEmployeesAsync(Guid companyId,
        EmployeeReadScope readScope, CancellationToken ct)
    {
        EnsureCompany(companyId);
        var query = OrganizationRepository.ApplyEmployeeReadScope(
            db.Employees.IgnoreQueryFilters().AsNoTracking().Where(e => e.CompanyId == companyId), readScope);
        return await ReadEmployeesAsync(query, companyId, ct);
    }

    public async Task<Dictionary<Guid, TimekeepingOrganizationEmployee>> EmployeesByIdsAsync(Guid companyId,
        Guid[] employeeIds, CancellationToken ct)
    {
        EnsureCompany(companyId);
        var ids = employeeIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        var query = db.Employees.IgnoreQueryFilters().AsNoTracking().Where(e => e.CompanyId == companyId && ids.Contains(e.Id));
        return (await ReadEmployeesAsync(query, companyId, ct)).ToDictionary(e => e.Id);
    }

    private async Task<TimekeepingOrganizationEmployee[]> ReadEmployeesAsync(
        IQueryable<Organization.Domain.Entities.Employee> employees, Guid companyId, CancellationToken ct)
    {
        var departments = db.Departments.IgnoreQueryFilters().AsNoTracking().Where(department => department.CompanyId == companyId);
        var rows = await (from employee in employees
                          join department in departments on employee.DepartmentId equals department.Id into groupRows
                          from department in groupRows.DefaultIfEmpty()
                          orderby employee.LastName, employee.FirstName, employee.Id
                          select new
                          {
                              employee.Id, employee.EmployeeNumber, employee.FirstName, employee.MiddleName, employee.LastName,
                              employee.NameSuffix, employee.BiometricsId, employee.DepartmentId,
                              DepartmentName = department != null ? department.Name : null
                          }).ToArrayAsync(ct);
        return rows.Select(e => new TimekeepingOrganizationEmployee(e.Id, e.EmployeeNumber,
            string.Join(" ", new[] { e.FirstName, e.MiddleName, e.LastName, e.NameSuffix }
                .Where(part => !string.IsNullOrWhiteSpace(part))), e.BiometricsId, e.DepartmentId, e.DepartmentName)).ToArray();
    }

    private void EnsureCompany(Guid companyId)
    {
        if (scope is null)
        {
            if (!db.IsSetup) throw new UnauthorizedAccessException();
            return;
        }
        if (scope.CompanyId != companyId ||
            !scope.CanReadCompany(companyId) && !scope.CanWriteCompany(companyId))
            throw new UnauthorizedAccessException();
    }
}
