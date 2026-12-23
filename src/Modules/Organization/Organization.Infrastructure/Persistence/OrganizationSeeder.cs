using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence;

public sealed class OrganizationSeeder(OrganizationDbContext db)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        await EnsureAsync(new Department { Id = new Guid("566f4400-022d-407a-b907-000000000000"), Name = "Human Resources" }, ct);
        await EnsureAsync(new Department { Id = new Guid("566f4400-022d-407a-b907-000000000001"), Name = "Administration" }, ct);
        await EnsureAsync(new Position { Id = new Guid("566f4400-022d-407a-b907-000000000010"), Name = "HR Officer" }, ct);
        await EnsureAsync(new Position { Id = new Guid("566f4400-022d-407a-b907-000000000011"), Name = "Manager" }, ct);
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
    }

    private async Task EnsureAsync<T>(T entity, CancellationToken ct) where T : class
    {
        var id = (Guid)db.Entry(entity).Property("Id").CurrentValue!;
        if (!await db.Set<T>().AnyAsync(x => EF.Property<Guid>(x, "Id") == id, ct)) db.Add(entity);
    }
}
