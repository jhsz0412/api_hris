using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class PositionTests
{
    private sealed class NoUsage : IDepartmentUsageDirectory
    {
        public Task<bool> IsReferencedByIdentityAsync(Guid departmentId, CancellationToken ct) => Task.FromResult(false);
    }

    private static PositionRequest PositionInput(string code, string title, string? description = null,
        string? jobLevel = null, string? jobClassification = null, bool active = true, byte[]? rowVersion = null) => new()
    {
        Code = code,
        Title = title,
        Description = description,
        JobLevel = jobLevel,
        JobClassification = jobClassification,
        IsActive = active,
        RowVersion = rowVersion
    };

    private static DepartmentPositionRequest AssignmentInput(Guid departmentId, Guid positionId, int? headcount = null,
        bool active = true, byte[]? rowVersion = null) => new()
    {
        DepartmentId = departmentId,
        PositionId = positionId,
        AuthorizedHeadcount = headcount,
        IsActive = active,
        RowVersion = rowVersion
    };

    private static DepartmentRequest DepartmentInput(string code, string name) => new() { Code = code, Name = name };

    private static async Task<(OrganizationDbContext Db, PositionService Positions, DepartmentPositionService Assignments,
        EmployeeService Employees, DepartmentService Departments)> CreateAsync()
    {
        var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await new OrganizationSeeder(db).SeedAsync();
        var repository = new OrganizationRepository(db);
        return (db, new PositionService(repository), new DepartmentPositionService(repository),
            new EmployeeService(repository), new DepartmentService(repository, new NoUsage()));
    }

    private static async Task<EmployeeRequest> EmployeeInputAsync(OrganizationDbContext db, string number,
        Guid departmentId, Guid positionId, bool active = true, string? preferredName = null, byte[]? rowVersion = null)
    {
        var typeId = await db.EmploymentTypes.Select(x => x.Id).FirstAsync();
        var statusId = await db.EmploymentStatuses.Where(s => s.AllowsAccess == active).Select(s => s.Id).FirstAsync();
        return new EmployeeRequest
        {
            EmployeeNumber = number,
            FirstName = "Test",
            PreferredName = preferredName,
            LastName = number,
            DepartmentId = departmentId,
            PositionId = positionId,
            EmploymentTypeId = typeId,
            EmploymentStatusId = statusId,
            OriginalHireDate = new DateOnly(2020, 1, 1),
            CurrentEmploymentStartDate = new DateOnly(2020, 1, 1),
            SeparationDate = active ? null : new DateOnly(2021, 1, 1),
            RowVersion = rowVersion
        };
    }

    [Fact]
    public async Task CreatesUpdatesAndEnforcesPositionUniquenessAndValidation()
    {
        var (db, positions, _, _, _) = await CreateAsync();
        await using var _ = db;

        var seeded = await positions.ListAsync(default);
        Assert.Equal(new[] { "HR-OFFICER", "MANAGER" }, seeded.Select(p => p.Code).ToArray());
        Assert.All(seeded, p => Assert.Equal(2, p.DepartmentAssignmentCount));
        var manager = seeded.Single(p => p.Code == "MANAGER");
        Assert.Equal(1, manager.ActiveEmployeeCount);
        Assert.Equal(1, manager.EmployeeCount);
        Assert.Equal(0, seeded.Single(p => p.Code == "HR-OFFICER").EmployeeCount);

        var created = await positions.SaveAsync(null, PositionInput("it-support", "  IT Support Specialist  ",
            "  Handles desktop support.  ", " Level 2 ", " Technical "), default);
        Assert.Equal("it-support", created.Code);
        Assert.Equal("IT Support Specialist", created.Title);
        Assert.Equal("Handles desktop support.", created.Description);
        Assert.Equal("Level 2", created.JobLevel);
        Assert.Equal("Technical", created.JobClassification);
        Assert.True(created.IsActive);
        Assert.Equal(0, created.DepartmentAssignmentCount);
        Assert.Equal(0, created.EmployeeCount);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            positions.SaveAsync(null, PositionInput("IT-SUPPORT", "Another Title"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            positions.SaveAsync(null, PositionInput("OTHER", "it support specialist"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            positions.SaveAsync(null, PositionInput("BAD CODE", "Bad Code"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            positions.SaveAsync(null, PositionInput("BLANK", "   "), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            positions.SaveAsync(null, PositionInput(new string('X', 31), "Too Long"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            positions.SaveAsync(null, PositionInput("TOOLONG", "Toolong", new string('d', 501)), default));

        await Assert.ThrowsAsync<StaleRecordException>(() =>
            positions.SaveAsync(created.Id, PositionInput("it-support", "IT Support Specialist", rowVersion: [1]), default));

        var updated = await positions.SaveAsync(created.Id, PositionInput("IT-SUPPORT", "IT Support Specialist",
            "  Escalation support.  ", " Level 3 ", " Technical ", rowVersion: created.RowVersion), default);
        Assert.Equal("IT-SUPPORT", updated.Code);
        Assert.Equal("Escalation support.", updated.Description);
        Assert.Equal("Level 3", updated.JobLevel);

        var detail = await positions.GetAsync(created.Id, default);
        Assert.Equal("IT Support Specialist", detail.Title);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => positions.GetAsync(Guid.NewGuid(), default));

        // Unreferenced positions can be deactivated and reactivated, and stale status writes are rejected.
        await Assert.ThrowsAsync<StaleRecordException>(() =>
            positions.SetStatusAsync(created.Id, new PositionStatusRequest(false, [1]), default));
        var inactive = await positions.SetStatusAsync(created.Id, new PositionStatusRequest(false, updated.RowVersion), default);
        Assert.False(inactive.IsActive);
        var unchanged = await positions.SetStatusAsync(created.Id, new PositionStatusRequest(false, inactive.RowVersion), default);
        Assert.False(unchanged.IsActive);
        var reactivated = await positions.SetStatusAsync(created.Id, new PositionStatusRequest(true, inactive.RowVersion), default);
        Assert.True(reactivated.IsActive);
    }

    [Fact]
    public async Task DepartmentPositionsEnforceUniquePairsReferencesAndHeadcount()
    {
        var (db, positions, assignments, employees, departments) = await CreateAsync();
        await using var _ = db;

        var it = await departments.SaveAsync(null, DepartmentInput("IT", "Information Technology"), default);
        var developer = await positions.SaveAsync(null, PositionInput("DEV", "Developer"), default);
        var inactivePosition = await positions.SaveAsync(null, PositionInput("LEGACY", "Legacy Operator", active: false), default);

        var assigned = await assignments.SaveAsync(null, AssignmentInput(it.Id, developer.Id), default);
        Assert.Equal("IT", assigned.DepartmentCode);
        Assert.Equal("Information Technology", assigned.DepartmentName);
        Assert.Equal("DEV", assigned.PositionCode);
        Assert.Equal("Developer", assigned.PositionTitle);
        Assert.Null(assigned.AuthorizedHeadcount);
        Assert.True(assigned.IsActive);
        Assert.Equal(0, assigned.ActiveEmployeeCount);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            assignments.SaveAsync(null, AssignmentInput(it.Id, developer.Id), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            assignments.SaveAsync(null, AssignmentInput(Guid.NewGuid(), developer.Id), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            assignments.SaveAsync(null, AssignmentInput(it.Id, Guid.NewGuid()), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            assignments.SaveAsync(null, AssignmentInput(it.Id, inactivePosition.Id), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            assignments.SaveAsync(null, AssignmentInput(it.Id, OrganizationSeeder.ManagerPositionId, headcount: -1), default));

        var limited = await assignments.SaveAsync(assigned.Id,
            AssignmentInput(it.Id, developer.Id, headcount: 1, rowVersion: assigned.RowVersion), default);
        Assert.Equal(1, limited.AuthorizedHeadcount);

        var first = await employees.SaveAsync(null, await EmployeeInputAsync(db, "DEV-01", it.Id, developer.Id), default);
        var blockedInput = await EmployeeInputAsync(db, "DEV-02", it.Id, developer.Id);
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(null, blockedInput, default));

        // The position must be available within the selected department.
        var unassignedPair = await EmployeeInputAsync(db, "HR-99", it.Id, OrganizationSeeder.HrOfficerPositionId);
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(null, unassignedPair, default));

        var expanded = await assignments.SaveAsync(limited.Id,
            AssignmentInput(it.Id, developer.Id, headcount: 2, rowVersion: limited.RowVersion), default);
        var second = await employees.SaveAsync(null, await EmployeeInputAsync(db, "DEV-02", it.Id, developer.Id), default);
        var thirdInput = await EmployeeInputAsync(db, "DEV-03", it.Id, developer.Id);
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(null, thirdInput, default));

        var detail = await assignments.GetAsync(assigned.Id, default);
        Assert.Equal(2, detail.ActiveEmployeeCount);
        Assert.Equal(2, detail.TotalEmployeeCount);
        var listed = await assignments.ListAsync(it.Id, null, default);
        Assert.Single(listed);
        Assert.Equal(2, (await positions.GetAsync(developer.Id, default)).ActiveEmployeeCount);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, expanded.AuthorizedHeadcount);
    }

    [Fact]
    public async Task DeactivationDeletionAndEmployeeAssignmentRulesPreserveHistory()
    {
        var (db, positions, assignments, employees, departments) = await CreateAsync();
        await using var _ = db;

        var ops = await departments.SaveAsync(null, DepartmentInput("OPS", "Operations"), default);
        var analyst = await positions.SaveAsync(null, PositionInput("ANALYST", "Operations Analyst"), default);
        var historical = await assignments.SaveAsync(null, AssignmentInput(ops.Id, analyst.Id), default);

        var separated = await employees.SaveAsync(null,
            await EmployeeInputAsync(db, "OPS-01", ops.Id, analyst.Id, active: false), default);

        // A non-active employee does not block deactivation, but any employee reference blocks deletion.
        var inactiveAssignment = await assignments.SetStatusAsync(historical.Id,
            new DepartmentPositionStatusRequest(false, historical.RowVersion), default);
        Assert.False(inactiveAssignment.IsActive);
        var inactivePosition = await positions.SetStatusAsync(analyst.Id,
            new PositionStatusRequest(false, (await positions.GetAsync(analyst.Id, default)).RowVersion), default);
        Assert.False(inactivePosition.IsActive);

        // Existing employees keep their historical pair and can still be edited while it is inactive.
        var preserved = await employees.SaveAsync(separated.Id,
            await EmployeeInputAsync(db, "OPS-01", ops.Id, analyst.Id, active: false,
                preferredName: "Historic", rowVersion: separated.RowVersion), default);
        Assert.Equal("Historic", preserved.PreferredName);

        // Moving an employee onto an inactive pair or an unassigned pair is rejected.
        var mover = await employees.SaveAsync(null,
            await EmployeeInputAsync(db, "HR-77", OrganizationSeeder.HrDepartmentId,
                OrganizationSeeder.HrOfficerPositionId, active: false), default);
        var moveBackInput = await EmployeeInputAsync(db, "HR-77", ops.Id, analyst.Id, active: false,
            rowVersion: mover.RowVersion);
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(mover.Id, moveBackInput, default));
        var unassignedRole = await positions.SaveAsync(null, PositionInput("COORD", "Coordinator"), default);
        var moveToUnassigned = await EmployeeInputAsync(db, "HR-77", OrganizationSeeder.HrDepartmentId,
            unassignedRole.Id, active: false, rowVersion: mover.RowVersion);
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(mover.Id, moveToUnassigned, default));

        // An inactive assignment cannot be reactivated while its position is inactive.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            assignments.SetStatusAsync(inactiveAssignment.Id,
                new DepartmentPositionStatusRequest(true, inactiveAssignment.RowVersion), default));
        var activePosition = await positions.SetStatusAsync(analyst.Id,
            new PositionStatusRequest(true, inactivePosition.RowVersion), default);
        var activeAssignment = await assignments.SetStatusAsync(inactiveAssignment.Id,
            new DepartmentPositionStatusRequest(true, inactiveAssignment.RowVersion), default);
        Assert.True(activeAssignment.IsActive);

        // An active department-position assignment blocks deactivation of the position.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            positions.SetStatusAsync(analyst.Id, new PositionStatusRequest(false, activePosition.RowVersion), default));
        var switchedOff = await assignments.SetStatusAsync(activeAssignment.Id,
            new DepartmentPositionStatusRequest(false, activeAssignment.RowVersion), default);
        Assert.False(switchedOff.IsActive);

        // Any employee record (even separated) blocks deleting the assignment and, transitively, the position.
        await Assert.ThrowsAsync<InvalidOperationException>(() => assignments.DeleteAsync(historical.Id, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => positions.DeleteAsync(analyst.Id, default));

        // A fresh department / position / assignment with an active employee.
        var dept = await departments.SaveAsync(null, DepartmentInput("FIN", "Finance"), default);
        var accountant = await positions.SaveAsync(null, PositionInput("ACC", "Accountant"), default);
        var financeAssignment = await assignments.SaveAsync(null, AssignmentInput(dept.Id, accountant.Id), default);
        var activeEmployee = await employees.SaveAsync(null,
            await EmployeeInputAsync(db, "FIN-01", dept.Id, accountant.Id), default);

        var accountantVersion = (await positions.GetAsync(accountant.Id, default)).RowVersion;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            positions.SetStatusAsync(accountant.Id, new PositionStatusRequest(false, accountantVersion), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            assignments.SetStatusAsync(financeAssignment.Id,
                new DepartmentPositionStatusRequest(false, financeAssignment.RowVersion), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => assignments.DeleteAsync(financeAssignment.Id, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => positions.DeleteAsync(accountant.Id, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => departments.DeleteAsync(dept.Id, default));

        // Archive the employee and switch off the configuration; history still prevents deletion.
        await employees.ArchiveAsync(activeEmployee.Id, activeEmployee.RowVersion, Guid.NewGuid(), default);
        var offAssignment = await assignments.SetStatusAsync(financeAssignment.Id,
            new DepartmentPositionStatusRequest(false, financeAssignment.RowVersion), default);
        Assert.False(offAssignment.IsActive);
        var offPosition = await positions.SetStatusAsync(accountant.Id,
            new PositionStatusRequest(false, (await positions.GetAsync(accountant.Id, default)).RowVersion), default);
        Assert.False(offPosition.IsActive);
        var offDepartment = await departments.SetStatusAsync(dept.Id,
            new DepartmentStatusRequest(false, (await departments.GetAsync(dept.Id, default)).RowVersion), default);
        Assert.False(offDepartment.IsActive);

        await Assert.ThrowsAsync<InvalidOperationException>(() => assignments.DeleteAsync(financeAssignment.Id, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => positions.DeleteAsync(accountant.Id, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => departments.DeleteAsync(dept.Id, default));

        // Unreferenced records can be deleted.
        var emptyDept = await departments.SaveAsync(null, DepartmentInput("TMP", "Temporary"), default);
        var emptyPosition = await positions.SaveAsync(null, PositionInput("TMP", "Temporary Role"), default);
        await positions.DeleteAsync(emptyPosition.Id, default);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => positions.GetAsync(emptyPosition.Id, default));
        await departments.DeleteAsync(emptyDept.Id, default);

        // A position can be deactivated once its assignments are inactive and no active employees remain.
        var deactivated = await positions.SetStatusAsync(analyst.Id,
            new PositionStatusRequest(false, activePosition.RowVersion), default);
        Assert.False(deactivated.IsActive);
        Assert.Single(await assignments.ListAsync(ops.Id, null, default));
    }
}
