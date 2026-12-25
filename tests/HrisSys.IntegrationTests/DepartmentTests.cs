using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class DepartmentTests
{
    private sealed class FakeUsage : IDepartmentUsageDirectory
    {
        public bool Referenced { get; set; }
        public Task<bool> IsReferencedByIdentityAsync(Guid departmentId, CancellationToken ct) => Task.FromResult(Referenced);
    }

    private static DepartmentRequest Request(string code, string name, Guid? parent = null, Guid? head = null,
        bool active = true, int sortOrder = 0, byte[]? rowVersion = null) => new()
    {
        Code = code,
        Name = name,
        ParentDepartmentId = parent,
        DepartmentHeadEmployeeId = head,
        IsActive = active,
        SortOrder = sortOrder,
        RowVersion = rowVersion
    };

    private static async Task<(OrganizationDbContext Db, DepartmentService Service, FakeUsage Usage, Guid DefaultEmployeeId)> CreateAsync()
    {
        var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await new OrganizationSeeder(db).SeedAsync();
        var usage = new FakeUsage();
        return (db, new DepartmentService(new OrganizationRepository(db), usage), usage, OrganizationSeeder.DefaultEmployeeId);
    }

    [Fact]
    public async Task CreatesHierarchyAndEnforcesUniqueCodeNameParentAndHeadRules()
    {
        var (db, service, _, adminId) = await CreateAsync();
        await using var _ = db;

        var seeded = await service.ListAsync(default);
        Assert.Equal(new[] { "HR", "ADMIN" }, seeded.Select(d => d.Code).ToArray());
        Assert.Equal(new[] { "Human Resources", "Administration" }, seeded.Select(d => d.Name).ToArray());

        var it = await service.SaveAsync(null, Request("IT", "Information Technology", head: adminId, sortOrder: 3), default);
        Assert.Equal("IT", it.Code);
        Assert.Equal("System Administrator", it.DepartmentHeadName);
        Assert.True(it.IsActive);

        var child = await service.SaveAsync(null, Request("SD", "Software Development", it.Id, sortOrder: 1), default);
        Assert.Equal(it.Id, child.ParentDepartmentId);
        Assert.Equal("Information Technology", child.ParentDepartmentName);

        var parent = (await service.ListAsync(default)).Single(d => d.Id == it.Id);
        Assert.Equal(1, parent.ChildDepartmentCount);
        Assert.Equal(0, parent.EmployeeCount);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(null, Request("it", "Another Name"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(null, Request("OTHER", "information technology"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Request("BAD", "Bad Parent", parent: Guid.NewGuid()), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Request("BAD2", "Bad Head", head: Guid.NewGuid()), default));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(it.Id, Request("IT", "Information Technology", parent: it.Id, rowVersion: it.RowVersion), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(it.Id, Request("IT", "Information Technology", parent: child.Id, rowVersion: it.RowVersion), default));
        await Assert.ThrowsAsync<StaleRecordException>(() =>
            service.SaveAsync(it.Id, Request("IT", "Information Technology", head: adminId, rowVersion: [1]), default));

        var updated = await service.SaveAsync(it.Id, new DepartmentRequest
        {
            Code = "IT",
            Name = "Information Technology",
            Description = "  Builds and runs software systems.  ",
            ParentDepartmentId = null,
            DepartmentHeadEmployeeId = adminId,
            IsActive = true,
            SortOrder = 5,
            RowVersion = it.RowVersion
        }, default);
        Assert.Equal("Builds and runs software systems.", updated.Description);
        Assert.Equal(5, updated.SortOrder);
        Assert.Equal(1, updated.ChildDepartmentCount);

        var detail = await service.GetAsync(child.Id, default);
        Assert.Equal("Software Development", detail.Name);
    }

    [Fact]
    public async Task DepartmentHeadMustBeActiveAndNonArchived()
    {
        var (db, service, _, _) = await CreateAsync();
        await using var _ = db;
        var repository = new OrganizationRepository(db);
        var employees = new EmployeeService(repository);
        var department = (await service.ListAsync(default)).First();
        var input = new EmployeeRequest
        {
            EmployeeNumber = "SEP-01", FirstName = "Separated", LastName = "Employee",
            DepartmentId = department.Id,
            PositionId = OrganizationSeeder.HrOfficerPositionId,
            EmploymentTypeId = (await repository.EmploymentTypesListAsync(default)).First().Id,
            EmploymentStatusId = await db.EmploymentStatuses.Where(s => !s.AllowsAccess).Select(s => s.Id).FirstAsync(),
            OriginalHireDate = new DateOnly(2020, 1, 1), CurrentEmploymentStartDate = new DateOnly(2020, 1, 1),
            SeparationDate = new DateOnly(2021, 1, 1)
        };
        var separated = await employees.SaveAsync(null, input, default);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Request("OPS", "Operations", head: separated.Id), default));

        var activeInput = new EmployeeRequest
        {
            EmployeeNumber = "ACT-01", FirstName = "Active", LastName = "Employee",
            DepartmentId = department.Id,
            PositionId = input.PositionId, EmploymentTypeId = input.EmploymentTypeId,
            EmploymentStatusId = await db.EmploymentStatuses.Where(s => s.AllowsAccess).Select(s => s.Id).FirstAsync(),
            OriginalHireDate = new DateOnly(2020, 1, 1), CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
        };
        var active = await employees.SaveAsync(null, activeInput, default);
        var ops = await service.SaveAsync(null, Request("OPS", "Operations", head: active.Id), default);
        Assert.Equal("Active Employee", ops.DepartmentHeadName);

        await employees.ArchiveAsync(active.Id, active.RowVersion, Guid.NewGuid(), default);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SaveAsync(null, Request("FIN", "Finance", head: active.Id), default));
    }

    [Fact]
    public async Task StatusDeactivationAndDeletionRespectDependentsAndIdentityScopes()
    {
        var (db, service, usage, adminId) = await CreateAsync();
        await using var _ = db;
        var repository = new OrganizationRepository(db);
        var employees = new EmployeeService(repository);
        var assignments = new DepartmentPositionService(repository);

        var parent = await service.SaveAsync(null, Request("IT", "Information Technology", sortOrder: 3), default);
        var child = await service.SaveAsync(null, Request("SD", "Software Development", parent.Id, sortOrder: 1), default);

        // Active child blocks deactivation through both the status endpoint and full update.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SetStatusAsync(parent.Id, new DepartmentStatusRequest(false, parent.RowVersion), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveAsync(parent.Id, Request("IT", "Information Technology", active: false, rowVersion: parent.RowVersion), default));

        var childInactive = await service.SetStatusAsync(child.Id, new DepartmentStatusRequest(false, child.RowVersion), default);
        Assert.False(childInactive.IsActive);
        var parentInactive = await service.SetStatusAsync(parent.Id, new DepartmentStatusRequest(false, parent.RowVersion), default);
        Assert.False(parentInactive.IsActive);

        // A child cannot be reactivated while its parent is inactive.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SetStatusAsync(child.Id, new DepartmentStatusRequest(true, childInactive.RowVersion), default));

        var parentActive = await service.SetStatusAsync(parent.Id, new DepartmentStatusRequest(true, parentInactive.RowVersion), default);
        var childActive = await service.SetStatusAsync(child.Id, new DepartmentStatusRequest(true, childInactive.RowVersion), default);
        Assert.True(parentActive.IsActive);
        Assert.True(childActive.IsActive);

        // An active employee blocks deactivation and any employee record blocks deletion.
        var assignment = await assignments.SaveAsync(null, new DepartmentPositionRequest
        {
            DepartmentId = child.Id,
            PositionId = OrganizationSeeder.HrOfficerPositionId
        }, default);
        var employee = await employees.SaveAsync(null, new EmployeeRequest
        {
            EmployeeNumber = "DEV-01", FirstName = "Dev", LastName = "One",
            DepartmentId = child.Id,
            PositionId = OrganizationSeeder.HrOfficerPositionId,
            EmploymentTypeId = (await repository.EmploymentTypesListAsync(default)).First().Id,
            EmploymentStatusId = await db.EmploymentStatuses.Where(s => s.AllowsAccess).Select(s => s.Id).FirstAsync(),
            OriginalHireDate = new DateOnly(2020, 1, 1), CurrentEmploymentStartDate = new DateOnly(2020, 1, 1)
        }, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SetStatusAsync(child.Id, new DepartmentStatusRequest(false, childActive.RowVersion), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(child.Id, default));

        var refreshedChild = await service.GetAsync(child.Id, default);
        Assert.Equal(1, refreshedChild.EmployeeCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(parent.Id, default));

        // Archived employees still preserve historical references.
        var archived = await employees.ArchiveAsync(employee.Id, employee.RowVersion, Guid.NewGuid(), default);
        Assert.True(archived.IsArchived);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(child.Id, default));

        // Active department-position assignments also block department deactivation until they are turned off.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SetStatusAsync(child.Id, new DepartmentStatusRequest(false, refreshedChild.RowVersion), default));
        var inactiveAssignment = await assignments.SetStatusAsync(assignment.Id,
            new DepartmentPositionStatusRequest(false, assignment.RowVersion), default);
        Assert.False(inactiveAssignment.IsActive);
        var afterArchive = await service.SetStatusAsync(child.Id, new DepartmentStatusRequest(false, refreshedChild.RowVersion), default);
        Assert.False(afterArchive.IsActive);

        // Leaf departments with no employee records can be deleted unless Identity scopes reference them.
        var ops = await service.SaveAsync(null, Request("OPS", "Operations"), default);
        usage.Referenced = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(ops.Id, default));
        usage.Referenced = false;
        await service.DeleteAsync(ops.Id, default);
        Assert.DoesNotContain(await service.ListAsync(default), d => d.Id == ops.Id);
    }
}
