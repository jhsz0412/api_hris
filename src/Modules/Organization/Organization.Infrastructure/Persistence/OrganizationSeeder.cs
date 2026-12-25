using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence;

public sealed class OrganizationSeeder(OrganizationDbContext db)
{
    public static readonly Guid DefaultEmployeeId = new("566f4400-022d-407a-b907-000000000100");
    public static readonly Guid HrDepartmentId = new("566f4400-022d-407a-b907-000000000000");
    public static readonly Guid AdminDepartmentId = new("566f4400-022d-407a-b907-000000000001");
    public static readonly Guid HrOfficerPositionId = new("566f4400-022d-407a-b907-000000000010");
    public static readonly Guid ManagerPositionId = new("566f4400-022d-407a-b907-000000000011");

    public async Task SeedAsync(CancellationToken ct = default)
    {
        await EnsureAsync(SeedDepartment(HrDepartmentId, "HR", "Human Resources",
            "Manages recruitment, employee relations, benefits and personnel records.", 1), ct);
        await EnsureAsync(SeedDepartment(AdminDepartmentId, "ADMIN", "Administration",
            "General administration, facilities and executive support.", 2), ct);
        await EnsureAsync(SeedPosition(HrOfficerPositionId, "HR-OFFICER", "HR Officer"), ct);
        await EnsureAsync(SeedPosition(ManagerPositionId, "MANAGER", "Manager"), ct);
        await EnsureAsync(SeedDepartmentPosition(new Guid("566f4400-022d-407a-b907-000000000060"),
            HrDepartmentId, HrOfficerPositionId), ct);
        await EnsureAsync(SeedDepartmentPosition(new Guid("566f4400-022d-407a-b907-000000000061"),
            HrDepartmentId, ManagerPositionId), ct);
        await EnsureAsync(SeedDepartmentPosition(new Guid("566f4400-022d-407a-b907-000000000062"),
            AdminDepartmentId, HrOfficerPositionId), ct);
        await EnsureAsync(SeedDepartmentPosition(new Guid("566f4400-022d-407a-b907-000000000063"),
            AdminDepartmentId, ManagerPositionId), ct);
        await EnsureAsync(new EmploymentType { Id = new Guid("566f4400-022d-407a-b907-000000000020"), Name = "Regular" }, ct);
        await EnsureAsync(new EmploymentType { Id = new Guid("566f4400-022d-407a-b907-000000000021"), Name = "Contract" }, ct);
        await EnsureAsync(new EmploymentType { Id = new Guid("566f4400-022d-407a-b907-000000000022"), Name = "Probationary" }, ct);
        await EnsureAsync(new EmploymentStatus { Id = new Guid("566f4400-022d-407a-b907-000000000030"), Name = "Active", AllowsAccess = true }, ct);
        await EnsureAsync(new EmploymentStatus { Id = new Guid("566f4400-022d-407a-b907-000000000031"), Name = "On Leave", AllowsAccess = true }, ct);
        await EnsureAsync(new EmploymentStatus { Id = new Guid("566f4400-022d-407a-b907-000000000032"), Name = "Separated", AllowsAccess = false }, ct);
        await EnsureAsync(new WorkLocation { Id = new Guid("566f4400-022d-407a-b907-000000000040"), Name = "Main Office" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000050"), Name = "Resignation" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000051"), Name = "Retirement" }, ct);
        await EnsureAsync(new SeparationReason { Id = new Guid("566f4400-022d-407a-b907-000000000052"), Name = "End of Contract" }, ct);
        await db.SaveChangesAsync(ct);

        if (!await db.Employees.AnyAsync(e => e.Id == DefaultEmployeeId, ct))
        {
            var employee = new Employee
            {
                Id = DefaultEmployeeId,
                EmployeeNumber = "ADMIN-001",
                FirstName = "System",
                LastName = "Administrator",
                DepartmentId = AdminDepartmentId,
                PositionId = ManagerPositionId,
                EmploymentTypeId = new Guid("566f4400-022d-407a-b907-000000000020"),
                EmploymentStatusId = new Guid("566f4400-022d-407a-b907-000000000030"),
                WorkLocationId = new Guid("566f4400-022d-407a-b907-000000000040"),
                OriginalHireDate = new DateOnly(2020, 1, 1),
                CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
            };
            employee.Validate();
            db.Employees.Add(employee);
            await db.SaveChangesAsync(ct);
        }
    }

    private static Department SeedDepartment(Guid id, string code, string name, string description, int sortOrder)
    {
        var department = new Department
        {
            Id = id,
            Code = code,
            Name = name,
            Description = description,
            SortOrder = sortOrder,
            IsActive = true
        };
        department.Validate();
        return department;
    }

    private static Position SeedPosition(Guid id, string code, string title)
    {
        var position = new Position { Id = id, Code = code, Title = title, IsActive = true };
        position.Validate();
        return position;
    }

    private static DepartmentPosition SeedDepartmentPosition(Guid id, Guid departmentId, Guid positionId)
    {
        var assignment = new DepartmentPosition
        {
            Id = id,
            DepartmentId = departmentId,
            PositionId = positionId,
            IsActive = true
        };
        assignment.Validate();
        return assignment;
    }

    private async Task EnsureAsync<T>(T entity, CancellationToken ct) where T : class
    {
        var id = (Guid)db.Entry(entity).Property("Id").CurrentValue!;
        if (!await db.Set<T>().AnyAsync(x => EF.Property<Guid>(x, "Id") == id, ct)) db.Add(entity);
    }
}
