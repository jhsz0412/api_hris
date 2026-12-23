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

    public Task<List<DirectoryItem>> DepartmentsAsync(CancellationToken ct) =>
        db.Departments.AsNoTracking().OrderBy(x => x.Name).Select(x => new DirectoryItem(x.Id, x.Name, x.RowVersion)).ToListAsync(ct);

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

    public async Task<DirectoryItem> SaveDepartmentAsync(Guid? id, DirectoryRequest request, CancellationToken ct)
    {
        var item = id.HasValue ? await db.Departments.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new KeyNotFoundException() : new Department { Name = request.Name.Trim() };
        if (!id.HasValue) db.Add(item);
        else
        {
            if (request.RowVersion is null || !item.RowVersion.SequenceEqual(request.RowVersion)) throw new StaleRecordException();
            item.Name = request.Name.Trim();
        }
        await db.SaveChangesAsync(ct);
        return new(item.Id, item.Name, item.RowVersion);
    }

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
