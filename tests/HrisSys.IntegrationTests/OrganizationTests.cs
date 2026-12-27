using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class OrganizationTests
{
    [Fact]
    public async Task RejectsCyclesAndInvalidEmploymentDatesAndHidesPrivateData()
    {
        await using var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var seed = new OrganizationSeeder(db);
        await seed.SeedAsync();
        await seed.SeedAsync();
        var seededDepartment = await db.Departments.SingleAsync();
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, seededDepartment.Id);
        Assert.Equal("ADMIN", seededDepartment.Code);
        var seededPosition = await db.Positions.SingleAsync();
        Assert.Equal(OrganizationSeeder.ManagerPositionId, seededPosition.Id);
        Assert.Equal("MANAGER", seededPosition.Code);
        var seededLink = await db.DepartmentPositions.SingleAsync();
        Assert.Equal(seededDepartment.Id, seededLink.DepartmentId);
        Assert.Equal(seededPosition.Id, seededLink.PositionId);
        Assert.Equal(Company.DefaultId, (await db.Companies.SingleAsync()).Id);
        var defaultEmployee = await db.Employees.SingleAsync();
        Assert.Equal(OrganizationSeeder.DefaultEmployeeId, defaultEmployee.Id);
        Assert.Equal("ADMIN-001", defaultEmployee.EmployeeNumber);
        Assert.Equal(seededDepartment.Id, defaultEmployee.DepartmentId);
        Assert.Equal(seededPosition.Id, defaultEmployee.PositionId);
        Assert.False(defaultEmployee.IsArchived);
        var service = new EmployeeService(new OrganizationRepository(db));
        var department = await db.Departments.FirstAsync();
        var position = await db.Positions.FirstAsync();
        var type = await db.EmploymentTypes.FirstAsync();
        var status = await db.EmploymentStatuses.FirstAsync();
        EmployeeRequest Input(string number, Guid? supervisor = null, int start = 2022) => new()
        {
            EmployeeNumber = number, FirstName = "Test", LastName = "Employee", DepartmentId = department.Id,
            PositionId = position.Id, EmploymentTypeId = type.Id, EmploymentStatusId = status.Id,
            ReportsToEmployeeId = supervisor, OriginalHireDate = new(2020, 1, 1),
            CurrentEmploymentStartDate = new(start, 1, 1), DateOfBirth = new(1990, 1, 1), RowVersion = []
        };
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(null, Input("invalid", start: 2019), default));
        var manager = await service.SaveAsync(null, Input("m"), default);
        var report = await service.SaveAsync(null, Input("r", manager.Id), default);
        var created = (await service.ListAsync(false, true, default))
            .Where(e => e.Id != OrganizationSeeder.DefaultEmployeeId).ToArray();
        Assert.All(created, e => Assert.NotNull(e.DateOfBirth));
        Assert.All(await service.ListAsync(false, false, default), e => Assert.Null(e.DateOfBirth));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(manager.Id, Input("m", report.Id), default));
    }
}
