using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

// Adds back the legacy HR seed records that older regression scenarios create employees against.
// Production seeding intentionally contains only the single Administration/Manager structure.
public static class OrganizationTestSeeder
{
    public static async Task SeedAsync(OrganizationDbContext db, CancellationToken ct = default)
    {
        using var setup = db.BeginSetupScope();
        await new OrganizationSeeder(db).SeedAsync(ct);

        if (!await db.Departments.AnyAsync(d => d.Id == OrganizationSeeder.HrDepartmentId, ct))
        {
            var department = new Department
            {
                Id = OrganizationSeeder.HrDepartmentId,
                Code = "HR",
                Name = "Human Resources",
                Description = "Manages recruitment, employee relations, benefits and personnel records.",
                SortOrder = 2,
                IsActive = true
            };
            department.Validate();
            db.Departments.Add(department);
        }
        if (!await db.Positions.AnyAsync(p => p.Id == OrganizationSeeder.HrOfficerPositionId, ct))
        {
            var position = new Position
            {
                Id = OrganizationSeeder.HrOfficerPositionId,
                Code = "HR-OFFICER",
                Title = "HR Officer",
                IsActive = true
            };
            position.Validate();
            db.Positions.Add(position);
        }
        await db.SaveChangesAsync(ct);

        await EnsureLinkAsync(db, new Guid("566f4400-022d-407a-b907-000000000060"),
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId, ct);
        await EnsureLinkAsync(db, new Guid("566f4400-022d-407a-b907-000000000061"),
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.ManagerPositionId, ct);
        await EnsureLinkAsync(db, new Guid("566f4400-022d-407a-b907-000000000062"),
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.HrOfficerPositionId, ct);
    }

    private static async Task EnsureLinkAsync(OrganizationDbContext db, Guid id, Guid departmentId, Guid positionId,
        CancellationToken ct)
    {
        if (await db.DepartmentPositions.AnyAsync(x => x.Id == id, ct)) return;
        var link = new DepartmentPosition
        {
            Id = id,
            DepartmentId = departmentId,
            PositionId = positionId,
            IsActive = true
        };
        link.Validate();
        db.DepartmentPositions.Add(link);
        await db.SaveChangesAsync(ct);
    }
}
