using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

public sealed class PersonnelEmployeeDirectory(OrganizationDbContext db) : IPersonnelEmployeeDirectory, IPersonnelMovementDirectory
{
    public async Task<PersonnelEmployeeMovementSnapshot[]> ListMovementEmployeesAsync(Guid companyId, bool includeArchived, CancellationToken ct) =>
        await MovementEmployeeQuery(companyId, includeArchived, null).ToArrayAsync(ct);

    public async Task<PersonnelEmployeeMovementSnapshot?> FindMovementEmployeeAsync(Guid companyId, Guid employeeId, CancellationToken ct) =>
        await MovementEmployeeQuery(companyId, includeArchived: true, employeeId).SingleOrDefaultAsync(ct);

    public Task<PersonnelCompanyOption[]> ListCompaniesAsync(Guid[] companyIds, CancellationToken ct) =>
        companyIds.Length == 0
            ? Task.FromResult<PersonnelCompanyOption[]>([])
            : db.Companies.IgnoreQueryFilters().AsNoTracking()
                .Where(c => companyIds.Contains(c.Id))
                .OrderBy(c => c.DisplayName)
                .Select(c => new PersonnelCompanyOption(c.Id, c.Code, c.DisplayName))
                .ToArrayAsync(ct);

    public async Task<MovementTargetOptions> TargetOptionsAsync(Guid targetCompanyId, CancellationToken ct) =>
        new(
            await db.Departments.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == targetCompanyId && x.IsActive)
                .OrderBy(x => x.Name).Select(x => new PersonnelReferenceOption(x.Id, x.Name)).ToArrayAsync(ct),
            await db.Positions.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == targetCompanyId && x.IsActive)
                .OrderBy(x => x.Title).Select(x => new PersonnelReferenceOption(x.Id, x.Title)).ToArrayAsync(ct),
            await db.EmploymentTypes.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == targetCompanyId && x.IsActive)
                .OrderBy(x => x.Name).Select(x => new PersonnelReferenceOption(x.Id, x.Name)).ToArrayAsync(ct),
            await db.EmploymentStatuses.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == targetCompanyId && x.IsActive)
                .OrderBy(x => x.Name).Select(x => new PersonnelReferenceOption(x.Id, x.Name)).ToArrayAsync(ct),
            await db.WorkLocations.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == targetCompanyId)
                .OrderBy(x => x.Name).Select(x => new PersonnelReferenceOption(x.Id, x.Name)).ToArrayAsync(ct),
            await db.Employees.IgnoreQueryFilters().AsNoTracking().Where(x => x.CompanyId == targetCompanyId && !x.IsArchived)
                .OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ThenBy(x => x.EmployeeNumber)
                .Select(x => new PersonnelEmployeeOption(x.Id, x.EmployeeNumber, x.FirstName + " " + x.LastName))
                .ToArrayAsync(ct));

    public async Task<ResolvedMovementTargets> ValidateAndResolveTargetsAsync(Guid targetCompanyId, Guid? departmentId, Guid? positionId,
        Guid? employmentTypeId, Guid? employmentStatusId, Guid? reportsToEmployeeId, Guid? workLocationId, CancellationToken ct)
    {
        var company = await db.Companies.IgnoreQueryFilters().AsNoTracking().Where(c => c.Id == targetCompanyId)
            .Select(c => c.DisplayName).SingleOrDefaultAsync(ct)
            ?? throw new ArgumentException("Select a valid target company.");

        string? deptName = null;
        if (departmentId is Guid dId)
            deptName = await db.Departments.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CompanyId == targetCompanyId && x.Id == dId && x.IsActive)
                .Select(x => x.Name).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Select an active department in the target company.");

        string? posName = null;
        if (positionId is Guid pId)
            posName = await db.Positions.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CompanyId == targetCompanyId && x.Id == pId && x.IsActive)
                .Select(x => x.Title).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Select an active position in the target company.");

        string? typeName = null;
        if (employmentTypeId is Guid tId)
            typeName = await db.EmploymentTypes.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CompanyId == targetCompanyId && x.Id == tId && x.IsActive)
                .Select(x => x.Name).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Select an active employment type in the target company.");

        string? statusName = null;
        if (employmentStatusId is Guid sId)
            statusName = await db.EmploymentStatuses.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CompanyId == targetCompanyId && x.Id == sId && x.IsActive)
                .Select(x => x.Name).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Select an active employment status in the target company.");

        string? mgrName = null;
        if (reportsToEmployeeId is Guid mId)
            mgrName = await db.Employees.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CompanyId == targetCompanyId && x.Id == mId && !x.IsArchived)
                .Select(x => x.FirstName + " " + x.LastName).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Select an active supervisor in the target company.");

        string? locName = null;
        if (workLocationId is Guid lId)
            locName = await db.WorkLocations.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CompanyId == targetCompanyId && x.Id == lId)
                .Select(x => x.Name).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Select an active work location in the target company.");

        return new(company, deptName, posName, typeName, statusName, mgrName, locName);
    }

    private IQueryable<PersonnelEmployeeMovementSnapshot> MovementEmployeeQuery(Guid companyId, bool includeArchived, Guid? employeeId) =>
        from employee in db.Employees.AsNoTracking()
        join company in db.Companies.AsNoTracking() on employee.CompanyId equals company.Id
        join dept in db.Departments.AsNoTracking() on new { employee.CompanyId, Id = employee.DepartmentId } equals new { dept.CompanyId, dept.Id }
        join pos in db.Positions.AsNoTracking() on new { employee.CompanyId, Id = employee.PositionId } equals new { pos.CompanyId, pos.Id }
        join empType in db.EmploymentTypes.AsNoTracking() on new { employee.CompanyId, Id = employee.EmploymentTypeId } equals new { empType.CompanyId, empType.Id }
        join status in db.EmploymentStatuses.AsNoTracking() on new { employee.CompanyId, Id = employee.EmploymentStatusId } equals new { status.CompanyId, status.Id }
        join mgr in db.Employees.AsNoTracking() on new { employee.CompanyId, Id = employee.ReportsToEmployeeId } equals new { mgr.CompanyId, Id = (Guid?)mgr.Id } into mgrGroup
        from mgr in mgrGroup.DefaultIfEmpty()
        join loc in db.WorkLocations.AsNoTracking() on new { employee.CompanyId, Id = employee.WorkLocationId } equals new { loc.CompanyId, Id = (Guid?)loc.Id } into locGroup
        from loc in locGroup.DefaultIfEmpty()
        where employee.CompanyId == companyId && (includeArchived || !employee.IsArchived) && (employeeId == null || employee.Id == employeeId)
        orderby employee.LastName, employee.FirstName, employee.EmployeeNumber
        select new PersonnelEmployeeMovementSnapshot(
            employee.Id,
            employee.PersonId,
            employee.EmployeeNumber,
            employee.FirstName + " " + employee.LastName,
            employee.IsArchived,
            employee.CompanyId,
            company.DisplayName,
            employee.DepartmentId,
            dept.Name,
            employee.PositionId,
            pos.Title,
            employee.EmploymentTypeId,
            empType.Name,
            employee.EmploymentStatusId,
            status.Name,
            employee.ReportsToEmployeeId,
            mgr == null ? null : mgr.FirstName + " " + mgr.LastName,
            employee.WorkLocationId,
            loc == null ? null : loc.Name,
            employee.CurrentEmploymentStartDate,
            employee.RegularizationDate);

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
