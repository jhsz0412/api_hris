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

    public async Task ValidateReferencesAsync(Employee employee, Guid? originalDepartmentId, Guid? originalPositionId, CancellationToken ct)
    {
        var department = await db.Departments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == employee.DepartmentId, ct)
            ?? throw new ArgumentException("Invalid DepartmentId.");
        var position = await db.Positions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == employee.PositionId, ct)
            ?? throw new ArgumentException("Invalid PositionId.");
        if (!await db.EmploymentTypes.AnyAsync(x => x.Id == employee.EmploymentTypeId, ct))
            throw new ArgumentException("Invalid EmploymentTypeId.");
        if (!await db.EmploymentStatuses.AnyAsync(x => x.Id == employee.EmploymentStatusId, ct))
            throw new ArgumentException("Invalid EmploymentStatusId.");
        if (employee.WorkLocationId.HasValue && !await db.WorkLocations.AnyAsync(x => x.Id == employee.WorkLocationId, ct))
            throw new ArgumentException("Invalid WorkLocationId.");
        if (employee.SeparationReasonId.HasValue && !await db.SeparationReasons.AnyAsync(x => x.Id == employee.SeparationReasonId, ct))
            throw new ArgumentException("Invalid SeparationReasonId.");

        // Existing employees keep their historical department/position pair; only new or moved
        // assignments must reference an active department, active position and active assignment.
        var assignmentChanged = originalDepartmentId != employee.DepartmentId || originalPositionId != employee.PositionId;
        if (!assignmentChanged) return;
        if (!department.IsActive)
            throw new ArgumentException("Department must be active when assigning an employee.");
        if (!position.IsActive)
            throw new ArgumentException("Position must be active when assigning an employee.");
        var assignment = await db.DepartmentPositions.AsNoTracking().SingleOrDefaultAsync(x =>
            x.DepartmentId == employee.DepartmentId && x.PositionId == employee.PositionId && x.IsActive, ct)
            ?? throw new ArgumentException("The selected position is not available in the selected department.");
        if (assignment.AuthorizedHeadcount is int limit)
        {
            var currentHeadcount = await (from e in db.Employees.AsNoTracking()
                join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where e.Id != employee.Id && e.DepartmentId == employee.DepartmentId &&
                    e.PositionId == employee.PositionId && !e.IsArchived && status.AllowsAccess
                select e.Id).CountAsync(ct);
            if (currentHeadcount >= limit)
                throw new ArgumentException("The authorized headcount for this department-position assignment has been reached.");
        }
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

    public Task<Department?> FindDepartmentAsync(Guid id, CancellationToken ct) =>
        db.Departments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, ct);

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
        var hasAssignments = await db.DepartmentPositions.AnyAsync(a => a.DepartmentId == departmentId, ct);
        var hasActiveAssignments = hasAssignments &&
            await db.DepartmentPositions.AnyAsync(a => a.DepartmentId == departmentId && a.IsActive, ct);
        var hasAnyEmployees = await db.Employees.AnyAsync(e => e.DepartmentId == departmentId, ct);
        var hasActiveEmployees = await (from e in db.Employees.AsNoTracking()
            join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
            where e.DepartmentId == departmentId && !e.IsArchived && status.AllowsAccess
            select e.Id).AnyAsync(ct);
        return new DepartmentUsage(hasChildren, hasActiveChildren, hasAnyEmployees, hasActiveEmployees,
            hasAssignments, hasActiveAssignments);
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

    public async Task<List<PositionResponse>> PositionsListAsync(CancellationToken ct)
    {
        var positions = await db.Positions.AsNoTracking()
            .OrderBy(p => p.Title).ThenBy(p => p.Code).ToListAsync(ct);
        return await DescribePositionsAsync(positions, ct);
    }

    public async Task<PositionResponse> GetPositionAsync(Guid id, CancellationToken ct)
    {
        var position = await db.Positions.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException();
        return (await DescribePositionsAsync([position], ct))[0];
    }

    public async Task<Position> GetPositionEntityAsync(Guid id, CancellationToken ct) =>
        await db.Positions.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<Position?> FindPositionAsync(Guid id, CancellationToken ct) =>
        db.Positions.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> PositionCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.Positions.AnyAsync(p => p.NormalizedCode == normalizedCode && (exceptId == null || p.Id != exceptId), ct);

    public Task<bool> PositionTitleExistsAsync(string normalizedTitle, Guid? exceptId, CancellationToken ct) =>
        db.Positions.AnyAsync(p => p.Title.ToUpper() == normalizedTitle && (exceptId == null || p.Id != exceptId), ct);

    public async Task<PositionUsage> PositionUsageAsync(Guid positionId, CancellationToken ct)
    {
        var hasAssignments = await db.DepartmentPositions.AnyAsync(a => a.PositionId == positionId, ct);
        var hasActiveAssignments = hasAssignments &&
            await db.DepartmentPositions.AnyAsync(a => a.PositionId == positionId && a.IsActive, ct);
        var hasAnyEmployees = await db.Employees.AnyAsync(e => e.PositionId == positionId, ct);
        var hasActiveEmployees = await (from e in db.Employees.AsNoTracking()
            join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
            where e.PositionId == positionId && !e.IsArchived && status.AllowsAccess
            select e.Id).AnyAsync(ct);
        return new PositionUsage(hasAssignments, hasActiveAssignments, hasAnyEmployees, hasActiveEmployees);
    }

    public async Task<PositionResponse> WritePositionAsync(Func<Task<Position>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var position = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await DescribePositionsAsync([position], ct))[0];
    }

    public void AddPosition(Position position) => db.Positions.Add(position);

    public async Task DeletePositionAsync(Position position, CancellationToken ct)
    {
        db.Positions.Remove(position);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Position still has dependent records.");
        }
    }

    private async Task<List<PositionResponse>> DescribePositionsAsync(
        IReadOnlyCollection<Position> positions, CancellationToken ct)
    {
        var ids = positions.Select(p => p.Id).ToArray();
        var assignmentCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.DepartmentPositions.AsNoTracking().Where(a => ids.Contains(a.PositionId))
                .GroupBy(a => a.PositionId).Select(g => new { PositionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PositionId, x => x.Count, ct);
        var activeAssignmentCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.DepartmentPositions.AsNoTracking().Where(a => a.IsActive && ids.Contains(a.PositionId))
                .GroupBy(a => a.PositionId).Select(g => new { PositionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PositionId, x => x.Count, ct);
        var employeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await db.Employees.AsNoTracking().Where(e => !e.IsArchived && ids.Contains(e.PositionId))
                .GroupBy(e => e.PositionId).Select(g => new { PositionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PositionId, x => x.Count, ct);
        var activeEmployeeCounts = ids.Length == 0 ? new Dictionary<Guid, int>() :
            await (from e in db.Employees.AsNoTracking()
                   join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                   where !e.IsArchived && status.AllowsAccess && ids.Contains(e.PositionId)
                   group e by e.PositionId into g
                   select new { PositionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PositionId, x => x.Count, ct);

        return positions.Select(p => new PositionResponse(
            p.Id, p.Code, p.Title, p.Description, p.JobLevel, p.JobClassification, p.IsActive,
            activeAssignmentCounts.GetValueOrDefault(p.Id),
            assignmentCounts.GetValueOrDefault(p.Id),
            activeEmployeeCounts.GetValueOrDefault(p.Id),
            employeeCounts.GetValueOrDefault(p.Id),
            p.CreatedAtUtc, p.UpdatedAtUtc, p.RowVersion)).ToList();
    }

    public async Task<List<DepartmentPositionResponse>> DepartmentPositionsAsync(
        Guid? departmentId, Guid? positionId, CancellationToken ct)
    {
        var query = db.DepartmentPositions.AsNoTracking();
        if (departmentId.HasValue) query = query.Where(a => a.DepartmentId == departmentId.Value);
        if (positionId.HasValue) query = query.Where(a => a.PositionId == positionId.Value);
        var assignments = await query.ToListAsync(ct);
        var described = await DescribeDepartmentPositionsAsync(assignments, ct);
        return described.OrderBy(a => a.DepartmentName).ThenBy(a => a.PositionTitle).ToList();
    }

    public async Task<DepartmentPositionResponse> GetDepartmentPositionAsync(Guid id, CancellationToken ct)
    {
        var assignment = await db.DepartmentPositions.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new KeyNotFoundException();
        return (await DescribeDepartmentPositionsAsync([assignment], ct))[0];
    }

    public async Task<DepartmentPosition> GetDepartmentPositionEntityAsync(Guid id, CancellationToken ct) =>
        await db.DepartmentPositions.SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw new KeyNotFoundException();

    public Task<bool> DepartmentPositionExistsAsync(Guid departmentId, Guid positionId, Guid? exceptId, CancellationToken ct) =>
        db.DepartmentPositions.AnyAsync(a =>
            a.DepartmentId == departmentId && a.PositionId == positionId && (exceptId == null || a.Id != exceptId), ct);

    public async Task<DepartmentPositionUsage> DepartmentPositionUsageAsync(Guid departmentId, Guid positionId, CancellationToken ct)
    {
        var hasAnyEmployees = await db.Employees.AnyAsync(e => e.DepartmentId == departmentId && e.PositionId == positionId, ct);
        var hasActiveEmployees = await (from e in db.Employees.AsNoTracking()
            join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
            where e.DepartmentId == departmentId && e.PositionId == positionId && !e.IsArchived && status.AllowsAccess
            select e.Id).AnyAsync(ct);
        return new DepartmentPositionUsage(hasAnyEmployees, hasActiveEmployees);
    }

    public async Task<DepartmentPositionResponse> WriteDepartmentPositionAsync(
        Func<Task<DepartmentPosition>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
        var assignment = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return (await DescribeDepartmentPositionsAsync([assignment], ct))[0];
    }

    public void AddDepartmentPosition(DepartmentPosition assignment) => db.DepartmentPositions.Add(assignment);

    public async Task DeleteDepartmentPositionAsync(DepartmentPosition assignment, CancellationToken ct)
    {
        db.DepartmentPositions.Remove(assignment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new InvalidOperationException("Department-position assignment still has dependent records.");
        }
    }

    private async Task<List<DepartmentPositionResponse>> DescribeDepartmentPositionsAsync(
        IReadOnlyCollection<DepartmentPosition> assignments, CancellationToken ct)
    {
        var departmentIds = assignments.Select(a => a.DepartmentId).Distinct().ToArray();
        var positionIds = assignments.Select(a => a.PositionId).Distinct().ToArray();
        var departments = departmentIds.Length == 0 ? new Dictionary<Guid, Department>() :
            await db.Departments.AsNoTracking().Where(d => departmentIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, ct);
        var positions = positionIds.Length == 0 ? new Dictionary<Guid, Position>() :
            await db.Positions.AsNoTracking().Where(p => positionIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, ct);

        var totalCounts = new Dictionary<(Guid, Guid), int>();
        var activeCounts = new Dictionary<(Guid, Guid), int>();
        if (departmentIds.Length > 0 && positionIds.Length > 0)
        {
            var totals = await db.Employees.AsNoTracking()
                .Where(e => departmentIds.Contains(e.DepartmentId) && positionIds.Contains(e.PositionId))
                .GroupBy(e => new { e.DepartmentId, e.PositionId })
                .Select(g => new { g.Key.DepartmentId, g.Key.PositionId, Count = g.Count() })
                .ToListAsync(ct);
            foreach (var row in totals) totalCounts[(row.DepartmentId, row.PositionId)] = row.Count;

            var actives = await (from e in db.Employees.AsNoTracking()
                join status in db.EmploymentStatuses on e.EmploymentStatusId equals status.Id
                where !e.IsArchived && status.AllowsAccess &&
                    departmentIds.Contains(e.DepartmentId) && positionIds.Contains(e.PositionId)
                group e by new { e.DepartmentId, e.PositionId } into g
                select new { g.Key.DepartmentId, g.Key.PositionId, Count = g.Count() }).ToListAsync(ct);
            foreach (var row in actives) activeCounts[(row.DepartmentId, row.PositionId)] = row.Count;
        }

        return assignments.Select(a =>
        {
            var department = departments.GetValueOrDefault(a.DepartmentId);
            var position = positions.GetValueOrDefault(a.PositionId);
            return new DepartmentPositionResponse(
                a.Id, a.DepartmentId, department?.Code ?? string.Empty, department?.Name ?? string.Empty,
                a.PositionId, position?.Code ?? string.Empty, position?.Title ?? string.Empty,
                a.AuthorizedHeadcount, a.IsActive,
                activeCounts.GetValueOrDefault((a.DepartmentId, a.PositionId)),
                totalCounts.GetValueOrDefault((a.DepartmentId, a.PositionId)),
                a.CreatedAtUtc, a.UpdatedAtUtc, a.RowVersion);
        }).ToList();
    }

    public Task<List<DirectoryItem>> EmploymentTypesAsync(CancellationToken ct) =>
        db.EmploymentTypes.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> EmploymentStatusesAsync(CancellationToken ct) =>
        db.EmploymentStatuses.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> WorkLocationsAsync(CancellationToken ct) =>
        db.WorkLocations.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

    public Task<List<DirectoryItem>> SeparationReasonsAsync(CancellationToken ct) =>
        db.SeparationReasons.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);
}
