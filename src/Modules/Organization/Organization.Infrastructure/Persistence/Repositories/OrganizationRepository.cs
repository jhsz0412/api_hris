using System.Data;
using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Repositories;

public sealed class OrganizationRepository(OrganizationDbContext db) : IOrganizationRepository
{
    public Task<List<Employee>> EmployeesAsync(bool includeArchived, CancellationToken ct) =>
        db.Employees.AsNoTracking().Where(e => includeArchived || !e.IsArchived).OrderBy(e => e.EmployeeNumber).ToListAsync(ct);

    public async Task<Employee> GetAsync(Guid id, CancellationToken ct) =>
        await db.Employees.SingleOrDefaultAsync(e => e.Id == id, ct) ?? throw new KeyNotFoundException();

    public async Task<Guid?> SupervisorAsync(Guid id, CancellationToken ct)
    {
        var supervisor = await db.Employees.Where(e => e.Id == id && !e.IsArchived)
            .Select(e => new { e.ReportsToEmployeeId }).SingleOrDefaultAsync(ct);
        return (supervisor ?? throw new ArgumentException("Unknown or archived supervisor.")).ReportsToEmployeeId;
    }

    public async Task ValidateReferencesAsync(Employee employee, CancellationToken ct)
    {
        if (!await db.Departments.AnyAsync(x => x.Id == employee.DepartmentId, ct))
            throw new ArgumentException("Invalid DepartmentId.");
        if (!await db.Positions.AnyAsync(x => x.Id == employee.PositionId, ct))
            throw new ArgumentException("Invalid PositionId.");
        if (!await db.EmploymentTypes.AnyAsync(x => x.Id == employee.EmploymentTypeId, ct))
            throw new ArgumentException("Invalid EmploymentTypeId.");
        if (!await db.EmploymentStatuses.AnyAsync(x => x.Id == employee.EmploymentStatusId, ct))
            throw new ArgumentException("Invalid EmploymentStatusId.");
        if (employee.WorkLocationId.HasValue && !await db.WorkLocations.AnyAsync(x => x.Id == employee.WorkLocationId, ct))
            throw new ArgumentException("Invalid WorkLocationId.");
        if (employee.SeparationReasonId.HasValue && !await db.SeparationReasons.AnyAsync(x => x.Id == employee.SeparationReasonId, ct))
            throw new ArgumentException("Invalid SeparationReasonId.");
    }

    public void Add(Employee employee) => db.Employees.Add(employee);

    public async Task<EmployeeResponse> WriteAsync(Func<Task<Employee>> change, CancellationToken ct)
    {
        // Serialize the supervisor walk and write to prevent concurrent assignments creating a cycle.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var employee = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return EmployeeResponse.From(employee, true);
    }

    public async Task<List<DepartmentResponse>> DepartmentsAsync(CancellationToken ct)
    {
        var departments = await db.Departments.AsNoTracking()
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Name).ToListAsync(ct);
        return await DescribeDepartmentsAsync(departments, ct);
    }

    public async Task<DepartmentResponse> GetDepartmentAsync(Guid id, CancellationToken ct)
    {
        var department = await db.Departments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct)
            ?? throw new KeyNotFoundException();
        return (await DescribeDepartmentsAsync([department], ct))[0];
    }

    public async Task<Department> GetDepartmentEntityAsync(Guid id, CancellationToken ct) =>
        await db.Departments.SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<List<Department>> DepartmentHierarchyAsync(CancellationToken ct) =>
        db.Departments.AsNoTracking().ToListAsync(ct);

    public Task<bool> DepartmentCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.Departments.AnyAsync(d => d.NormalizedCode == normalizedCode && (exceptId == null || d.Id != exceptId), ct);

    public Task<bool> DepartmentNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct) =>
        db.Departments.AnyAsync(d => d.Name.ToUpper() == normalizedName && (exceptId == null || d.Id != exceptId), ct);

    public Task<bool> IsEligibleDepartmentHeadAsync(Guid employeeId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return (from e in db.Employees.AsNoTracking()
                join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where e.Id == employeeId && !e.IsArchived && status.AllowsAccess &&
                    e.CurrentEmploymentStartDate <= today && (e.SeparationDate == null || e.SeparationDate > today)
                select e.Id).AnyAsync(ct);
    }

    public async Task<DepartmentUsage> DepartmentUsageAsync(Guid departmentId, CancellationToken ct)
    {
        var hasChildren = await db.Departments.AnyAsync(d => d.ParentDepartmentId == departmentId, ct);
        var hasActiveChildren = hasChildren &&
            await db.Departments.AnyAsync(d => d.ParentDepartmentId == departmentId && d.IsActive, ct);
        var hasAnyEmployees = await db.Employees.AnyAsync(e => e.DepartmentId == departmentId, ct);
        var hasActiveEmployees = await (from e in db.Employees.AsNoTracking()
            join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
            where e.DepartmentId == departmentId && !e.IsArchived && status.AllowsAccess
            select e.Id).AnyAsync(ct);
        return new DepartmentUsage(hasChildren, hasActiveChildren, hasAnyEmployees, hasActiveEmployees);
    }

    public async Task<DepartmentResponse> WriteDepartmentAsync(Func<Task<Department>> change, CancellationToken ct)
    {
        // Serialize hierarchy validation and write to prevent concurrent moves creating a cycle.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var department = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await DescribeDepartmentsAsync([department], ct))[0];
    }

    public void AddDepartment(Department department) => db.Departments.Add(department);

    public async Task DeleteDepartmentAsync(Department department, CancellationToken ct)
    {
        db.Departments.Remove(department);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Department still has dependent records.");
        }
    }

    private async Task<List<DepartmentResponse>> DescribeDepartmentsAsync(
        IReadOnlyCollection<Department> departments, CancellationToken ct)
    {
        var ids = departments.Select(d => d.Id).ToArray();
        var parentIds = departments.Where(d => d.ParentDepartmentId.HasValue)
            .Select(d => d.ParentDepartmentId!.Value).Distinct().ToArray();
        var parentNames = parentIds.Length == 0 ? new Dictionary<Guid, string>() :
            await db.Departments.AsNoTracking().Where(d => parentIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var headIds = departments.Where(d => d.DepartmentHeadEmployeeId.HasValue)
            .Select(d => d.DepartmentHeadEmployeeId!.Value).Distinct().ToArray();
        var headNames = headIds.Length == 0 ? new Dictionary<Guid, string>() :
            await db.Employees.AsNoTracking().Where(e => headIds.Contains(e.Id))
                .Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName })
                .ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var employeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.Employees.AsNoTracking().Where(e => !e.IsArchived && ids.Contains(e.DepartmentId))
                .GroupBy(e => e.DepartmentId).Select(g => new { DepartmentId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.DepartmentId, x => x.Count, ct);
        var childCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.Departments.AsNoTracking()
                .Where(d => d.ParentDepartmentId.HasValue && ids.Contains(d.ParentDepartmentId.Value))
                .GroupBy(d => d.ParentDepartmentId!.Value).Select(g => new { DepartmentId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.DepartmentId, x => x.Count, ct);

        return departments.Select(d => new DepartmentResponse(
            d.Id, d.Code, d.Name, d.Description,
            d.ParentDepartmentId,
            d.ParentDepartmentId.HasValue ? parentNames.GetValueOrDefault(d.ParentDepartmentId.Value) : null,
            d.DepartmentHeadEmployeeId,
            d.DepartmentHeadEmployeeId.HasValue ? headNames.GetValueOrDefault(d.DepartmentHeadEmployeeId.Value) : null,
            d.IsActive, d.SortOrder,
            employeeCounts.GetValueOrDefault(d.Id), childCounts.GetValueOrDefault(d.Id),
            d.CreatedAtUtc, d.UpdatedAtUtc, d.RowVersion)).ToList();
    }

    public Task<List<DirectoryItem>> PositionsAsync(CancellationToken ct) =>
        db.Positions.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> EmploymentTypesAsync(CancellationToken ct) =>
        db.EmploymentTypes.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> EmploymentStatusesAsync(CancellationToken ct) =>
        db.EmploymentStatuses.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> WorkLocationsAsync(CancellationToken ct) =>
        db.WorkLocations.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> SeparationReasonsAsync(CancellationToken ct) =>
        db.SeparationReasons.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public async Task<DirectoryItem> SavePositionAsync(Guid? id, DirectoryRequest request, CancellationToken ct)
    {
        var item = id.HasValue ? await db.Positions.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new KeyNotFoundException() : new Position { Name = request.Name.Trim() };
        if (!id.HasValue) db.Add(item);
        else
        {
            if (request.RowVersion is null || !item.RowVersion.SequenceEqual(request.RowVersion)) throw new StaleRecordException();
            item.Name = request.Name.Trim();
        }
        await db.SaveChangesAsync(ct);
        return new(item.Id, item.Name, item.RowVersion);
    }
}
