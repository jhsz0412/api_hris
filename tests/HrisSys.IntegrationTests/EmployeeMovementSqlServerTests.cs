using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Services;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class EmployeeMovementSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task AssignmentTransferPreservesHistoryAndUpdatesTheEmployee()
    {
        await using var database = await IdentityTestDatabase.CreateAsync();
        var options = new DbContextOptionsBuilder<OrganizationDbContext>().UseSqlServer(database.Connection).Options;
        await using var db = new OrganizationDbContext(options);
        var service = new EmployeeService(new OrganizationRepository(db));
        var initial = new DateOnly(2024, 1, 1);
        var effective = new DateOnly(2025, 1, 1);
        var registeredBy = Guid.NewGuid();
        var movedBy = Guid.NewGuid();
        var employee = await service.SaveAsync(null, new EmployeeRequest
        {
            EmployeeNumber = "SQL-MOVE", FirstName = "Test", LastName = "Employee",
            DepartmentId = OrganizationSeeder.HrDepartmentId, PositionId = OrganizationSeeder.HrOfficerPositionId,
            EmploymentTypeId = OrganizationSeeder.PermanentTypeId, EmploymentStatusId = OrganizationSeeder.ActiveStatusId,
            OriginalHireDate = initial, CurrentEmploymentStartDate = initial
        }, registeredBy, default);
        var moved = await service.ChangeAssignmentAsync(employee.Id, new EmployeeAssignmentRequest
        {
            DepartmentId = OrganizationSeeder.AdminDepartmentId, PositionId = OrganizationSeeder.ManagerPositionId,
            EmploymentTypeId = OrganizationSeeder.ContractualTypeId, EffectiveFrom = effective, Reason = "Transfer",
            RowVersion = employee.RowVersion
        }, movedBy, default);

        await using var inspection = new OrganizationDbContext(options);
        var saved = await inspection.Employees.SingleAsync(e => e.Id == employee.Id);
        var periods = await inspection.EmployeeAssignments.Where(a => a.EmployeeId == employee.Id)
            .OrderBy(a => a.EffectiveFrom).ToArrayAsync();
        Assert.Equal(2, periods.Length);
        Assert.Equal(effective.AddDays(-1), periods[0].EffectiveTo);
        Assert.Equal(registeredBy, periods[0].ChangedByUserId);
        Assert.Null(periods[1].EffectiveTo);
        Assert.Equal(movedBy, periods[1].ChangedByUserId);
        Assert.Equal(periods[1].DepartmentId, saved.DepartmentId);
        Assert.Equal(periods[1].PositionId, saved.PositionId);
        Assert.Equal(periods[1].EmploymentTypeId, saved.EmploymentTypeId);
        Assert.NotEqual(employee.RowVersion, moved.RowVersion);
    }
}
