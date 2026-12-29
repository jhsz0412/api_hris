using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class EmployeeMovementTests
{
    private sealed class FixedCompanyContext : ICompanyContext
    {
        public Guid? CompanyId => Company.DefaultId;
        public bool CanReadCompany(Guid companyId) => companyId == Company.DefaultId;
        public bool CanWriteCompany(Guid companyId) => companyId == Company.DefaultId;
        public bool CanManageEmployment(Guid companyId) => companyId == Company.DefaultId;
    }

    private sealed class FixedScopeResolver(EmployeeReadScope scope) : IEmployeeReadScopeResolver
    {
        public EmployeeReadScope Scope { get; set; } = scope;
        public EmployeeReadScope Resolve(string permission = "employees.read") => Scope;
    }

    private static async Task<(OrganizationDbContext Db, OrganizationRepository Repository, EmployeeService Service)>
        CreateAsync()
    {
        var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await OrganizationTestSeeder.SeedAsync(db);
        var repository = new OrganizationRepository(db);
        return (db, repository, new EmployeeService(repository));
    }

    private static EmployeeRequest Input(
        string number,
        Guid? departmentId = null,
        Guid? positionId = null,
        Guid? employmentTypeId = null,
        Guid? employmentStatusId = null,
        string? firstName = null,
        string? lastName = null,
        Guid? reportsToEmployeeId = null,
        DateOnly? currentEmploymentStartDate = null,
        byte[]? rowVersion = null) => new()
    {
        EmployeeNumber = number,
        FirstName = firstName ?? "Test",
        LastName = lastName ?? "Employee",
        DepartmentId = departmentId ?? OrganizationSeeder.HrDepartmentId,
        PositionId = positionId ?? OrganizationSeeder.HrOfficerPositionId,
        ReportsToEmployeeId = reportsToEmployeeId,
        EmploymentTypeId = employmentTypeId ?? OrganizationSeeder.PermanentTypeId,
        EmploymentStatusId = employmentStatusId ?? OrganizationSeeder.ActiveStatusId,
        OriginalHireDate = currentEmploymentStartDate ?? new DateOnly(2020, 1, 1),
        CurrentEmploymentStartDate = currentEmploymentStartDate ?? new DateOnly(2020, 1, 1),
        RowVersion = rowVersion
    };

    private static EmployeeAssignmentRequest AssignmentRequest(
        Guid departmentId, Guid positionId, Guid employmentTypeId, Guid? supervisorId,
        DateOnly effectiveFrom, string reason, byte[]? rowVersion = null, Guid? personnelActionId = null) => new()
    {
        DepartmentId = departmentId,
        PositionId = positionId,
        SupervisorEmployeeId = supervisorId,
        EmploymentTypeId = employmentTypeId,
        EffectiveFrom = effectiveFrom,
        Reason = reason,
        RowVersion = rowVersion,
        PersonnelActionId = personnelActionId
    };

    private static EmploymentStatusChangeRequest StatusRequest(
        Guid employmentStatusId, DateOnly effectiveDate, string reason,
        byte[]? rowVersion = null, Guid? personnelActionId = null) => new()
    {
        EmploymentStatusId = employmentStatusId,
        EffectiveDate = effectiveDate,
        Reason = reason,
        RowVersion = rowVersion,
        PersonnelActionId = personnelActionId
    };

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task CreateSeedsInitialAssignmentAndStatusHistory()
    {
        var (db, _, service) = await CreateAsync();
        await using var _ = db;

        var actor = Guid.NewGuid();
        var start = new DateOnly(2021, 2, 1);
        var manager = await service.SaveAsync(null, Input("MOVE-MGR", firstName: "Maria", lastName: "Santos"), default);
        var created = await service.SaveAsync(null, Input("MOVE-01", firstName: "Juan", lastName: "Cruz",
            reportsToEmployeeId: manager.Id, currentEmploymentStartDate: start, employmentTypeId: OrganizationSeeder.ContractualTypeId),
            actor, default);

        var assignment = Assert.Single(await service.AssignmentsAsync(created.Id, default));
        Assert.True(assignment.IsCurrent);
        Assert.Equal(created.Id, assignment.EmployeeId);
        Assert.Equal(OrganizationSeeder.HrDepartmentId, assignment.DepartmentId);
        Assert.Equal("Human Resources", assignment.DepartmentName);
        Assert.Equal(OrganizationSeeder.HrOfficerPositionId, assignment.PositionId);
        Assert.Equal("HR Officer", assignment.PositionName);
        Assert.Equal(manager.Id, assignment.SupervisorEmployeeId);
        Assert.Equal("Maria Santos", assignment.SupervisorName);
        Assert.Equal(OrganizationSeeder.ContractualTypeId, assignment.EmploymentTypeId);
        Assert.Equal("Contractual", assignment.EmploymentTypeName);
        Assert.Equal(start, assignment.EffectiveFrom);
        Assert.Null(assignment.EffectiveTo);
        Assert.Equal("Initial employment assignment.", assignment.Reason);
        Assert.Equal(actor, assignment.ChangedByUserId);
        Assert.Null(assignment.PersonnelActionId);
        Assert.NotEqual(default, assignment.CreatedAtUtc);

        var history = Assert.Single(await service.EmploymentHistoryAsync(created.Id, default));
        Assert.Equal(created.Id, history.EmployeeId);
        Assert.Null(history.PreviousStatusId);
        Assert.Null(history.PreviousStatusName);
        Assert.Equal(OrganizationSeeder.ActiveStatusId, history.NewStatusId);
        Assert.Equal("Active", history.NewStatusName);
        Assert.Equal(start, history.EffectiveDate);
        Assert.Equal("Initial employment status.", history.Reason);
        Assert.Equal(actor, history.ChangedByUserId);
        Assert.Null(history.PersonnelActionId);
        Assert.NotEqual(default, history.CreatedAtUtc);

        var adminAssignment = Assert.Single(await service.AssignmentsAsync(OrganizationSeeder.DefaultEmployeeId, default));
        Assert.True(adminAssignment.IsCurrent);
        Assert.Equal(new DateOnly(2020, 1, 1), adminAssignment.EffectiveFrom);
        Assert.Equal("Administration", adminAssignment.DepartmentName);
        Assert.Equal("Manager", adminAssignment.PositionName);
        var adminHistory = Assert.Single(await service.EmploymentHistoryAsync(OrganizationSeeder.DefaultEmployeeId, default));
        Assert.Equal(OrganizationSeeder.ActiveStatusId, adminHistory.NewStatusId);
        Assert.Equal("Active", adminHistory.NewStatusName);
    }

    [Fact]
    public async Task CompanySeparationUsesTheConfiguredDispositionAndDoesNotWaitForFutureAssignments()
    {
        var (db, _, employees) = await CreateAsync();
        await using var _ = db;
        var company = await db.Companies.SingleAsync(x => x.Id == Company.DefaultId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,
            TimeZoneInfo.FindSystemTimeZoneById(company.TimeZone)).DateTime);
        var employee = await employees.SaveAsync(null, Input("MOVE-RETIRE"), Guid.NewGuid(), default);
        var initialAssignment = await db.EmployeeAssignments.SingleAsync(x => x.EmployeeId == employee.Id);
        initialAssignment.Close(today);
        var futureAssignment = new EmployeeAssignment
        {
            CompanyId = Company.DefaultId,
            EmployeeId = employee.Id,
            DepartmentId = OrganizationSeeder.HrDepartmentId,
            PositionId = OrganizationSeeder.HrOfficerPositionId,
            EmploymentTypeId = OrganizationSeeder.ContractualTypeId,
            EffectiveFrom = today.AddDays(1),
            Reason = "Future assignment",
        };
        futureAssignment.Validate();
        db.EmployeeAssignments.Add(futureAssignment);
        await db.SaveChangesAsync();
        var retirement = await db.SeparationReasons.SingleAsync(x => x.Name == "Retirement");
        var companyEmployment = new CompanyEmploymentService(db, new FixedCompanyContext(), TimeProvider.System);

        var result = await companyEmployment.SeparateAsync(employee.Id, new CompanySeparationRequest
        {
            EffectiveDate = today,
            SeparationReasonId = retirement.Id,
            Reason = "Retirement",
            ExecutionReference = "OFF-RETIRE-01"
        }, default);

        Assert.Equal(OrganizationSeeder.RetiredStatusId, result.EmploymentStatusId);
        Assert.False(result.AlreadySeparated);
        var assignments = await db.EmployeeAssignments.Where(x => x.EmployeeId == employee.Id)
            .OrderBy(x => x.EffectiveFrom).ToArrayAsync();
        Assert.Equal(today, assignments[0].EffectiveTo);
        Assert.Null(assignments[1].EffectiveTo);

        var replay = await companyEmployment.SeparateAsync(employee.Id, new CompanySeparationRequest
        {
            EffectiveDate = today,
            SeparationReasonId = retirement.Id,
            Reason = "Retirement",
            ExecutionReference = "OFF-RETIRE-01"
        }, default);
        Assert.True(replay.AlreadySeparated);
    }

    [Fact]
    public async Task AssignmentChangesClosePriorPeriodsAndPreserveHistory()
    {
        var (db, repository, service) = await CreateAsync();
        await using var _ = db;

        var manager = await service.SaveAsync(null, Input("MOVE-A-MGR", firstName: "Mina", lastName: "Manager"), default);
        var employee = await service.SaveAsync(null, Input("MOVE-A-01", firstName: "Alex", lastName: "Worker"), default);
        var firstDate = Today.AddDays(-10);
        var secondDate = Today.AddDays(-5);
        var actor = Guid.NewGuid();
        var personnelAction = Guid.NewGuid();

        var moved = await service.ChangeAssignmentAsync(employee.Id, AssignmentRequest(
            OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
            OrganizationSeeder.ContractualTypeId, manager.Id, firstDate,
            "Department transfer approved.", employee.RowVersion, personnelAction), actor, default);
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, moved.DepartmentId);
        Assert.Equal("Administration", moved.DepartmentName);
        Assert.Equal(OrganizationSeeder.ManagerPositionId, moved.PositionId);
        Assert.Equal("Manager", moved.PositionName);
        Assert.Equal(OrganizationSeeder.ContractualTypeId, moved.EmploymentTypeId);
        Assert.Equal("Contractual", moved.EmploymentTypeName);
        Assert.Equal(manager.Id, moved.ReportsToEmployeeId);
        Assert.Equal("Mina Manager", moved.SupervisorName);

        var afterFirst = await service.AssignmentsAsync(employee.Id, default);
        Assert.Equal(2, afterFirst.Count);
        Assert.Equal(1, afterFirst.Count(a => a.IsCurrent));
        var firstCurrent = afterFirst[0];
        Assert.Equal(firstDate, firstCurrent.EffectiveFrom);
        Assert.Null(firstCurrent.EffectiveTo);
        Assert.Equal("Department transfer approved.", firstCurrent.Reason);
        Assert.Equal(actor, firstCurrent.ChangedByUserId);
        Assert.Equal(personnelAction, firstCurrent.PersonnelActionId);
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, firstCurrent.DepartmentId);
        Assert.Equal(manager.Id, firstCurrent.SupervisorEmployeeId);
        var initial = afterFirst[1];
        Assert.False(initial.IsCurrent);
        Assert.Equal(new DateOnly(2020, 1, 1), initial.EffectiveFrom);
        Assert.Equal(firstDate.AddDays(-1), initial.EffectiveTo);
        Assert.Equal("Initial employment assignment.", initial.Reason);
        Assert.Equal(OrganizationSeeder.HrDepartmentId, initial.DepartmentId);
        Assert.True(initial.EffectiveTo < firstCurrent.EffectiveFrom);

        var secondActor = Guid.NewGuid();
        var secondMoved = await service.ChangeAssignmentAsync(employee.Id, AssignmentRequest(
            OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
            OrganizationSeeder.ProbationaryTypeId, null, secondDate,
            "Returned to HR.", moved.RowVersion), secondActor, default);
        Assert.Equal(OrganizationSeeder.HrDepartmentId, secondMoved.DepartmentId);
        Assert.Equal(OrganizationSeeder.HrOfficerPositionId, secondMoved.PositionId);
        Assert.Equal(OrganizationSeeder.ProbationaryTypeId, secondMoved.EmploymentTypeId);
        Assert.Null(secondMoved.ReportsToEmployeeId);
        Assert.Null(secondMoved.SupervisorName);

        var afterSecond = await service.AssignmentsAsync(employee.Id, default);
        Assert.Equal(3, afterSecond.Count);
        Assert.Equal(1, afterSecond.Count(a => a.IsCurrent));
        var secondCurrent = afterSecond[0];
        Assert.Equal(secondDate, secondCurrent.EffectiveFrom);
        Assert.Null(secondCurrent.EffectiveTo);
        Assert.Equal("Returned to HR.", secondCurrent.Reason);
        Assert.Equal(secondActor, secondCurrent.ChangedByUserId);
        Assert.Null(secondCurrent.PersonnelActionId);
        var middle = afterSecond[1];
        Assert.Equal(firstDate, middle.EffectiveFrom);
        Assert.Equal(secondDate.AddDays(-1), middle.EffectiveTo);
        Assert.Equal(actor, middle.ChangedByUserId);
        Assert.False(middle.IsCurrent);
        Assert.Equal(firstDate.AddDays(-1), afterSecond[2].EffectiveTo);
        Assert.True(middle.EffectiveTo < secondCurrent.EffectiveFrom);

        // Rejections leave the current assignment untouched.
        var beforeRejected = (await repository.CurrentAssignmentAsync(employee.Id, default))!;
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, manager.Id, secondDate, "Same date.", secondMoved.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, manager.Id, Today.AddDays(1), "Future date.", secondMoved.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(secondMoved.DepartmentId, secondMoved.PositionId, secondMoved.EmploymentTypeId,
                secondMoved.ReportsToEmployeeId, Today, "No change.", secondMoved.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(Guid.NewGuid(), secondMoved.PositionId, secondMoved.EmploymentTypeId,
                null, Today, "Unknown department.", secondMoved.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(secondMoved.DepartmentId, Guid.NewGuid(), secondMoved.EmploymentTypeId,
                null, Today, "Unknown position.", secondMoved.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(secondMoved.DepartmentId, secondMoved.PositionId, Guid.NewGuid(),
                null, Today, "Unknown employment type.", secondMoved.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(secondMoved.DepartmentId, secondMoved.PositionId, secondMoved.EmploymentTypeId,
                employee.Id, Today, "Self supervisor.", secondMoved.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(secondMoved.DepartmentId, secondMoved.PositionId, secondMoved.EmploymentTypeId,
                Guid.NewGuid(), Today, "Unknown supervisor.", secondMoved.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<StaleRecordException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, null, Today, "Stale.", [1]),
            Guid.NewGuid(), default));

        var unchanged = (await repository.CurrentAssignmentAsync(employee.Id, default))!;
        Assert.Equal(beforeRejected.Id, unchanged.Id);
        Assert.Equal(secondDate, unchanged.EffectiveFrom);
        Assert.Null(unchanged.EffectiveTo);
        Assert.Equal(3, (await service.AssignmentsAsync(employee.Id, default)).Count);

        // Supervisor cycles are rejected across the reporting chain.
        var chainTop = await service.SaveAsync(null, Input("MOVE-C-TOP", firstName: "Top", lastName: "Lead"), default);
        var chainReport = await service.SaveAsync(null, Input("MOVE-C-REP", reportsToEmployeeId: chainTop.Id), default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(chainTop.Id,
            AssignmentRequest(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.PermanentTypeId, chainReport.Id, Today, "Cycle.", chainTop.RowVersion),
            Guid.NewGuid(), default));

        // Archived employees are read-only.
        var archived = await service.ArchiveAsync(employee.Id, secondMoved.RowVersion, Guid.NewGuid(), default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeAssignmentAsync(employee.Id,
            AssignmentRequest(OrganizationSeeder.AdminDepartmentId, OrganizationSeeder.ManagerPositionId,
                OrganizationSeeder.ContractualTypeId, null, Today, "Archived.", archived.RowVersion),
            Guid.NewGuid(), default));
    }

    [Fact]
    public async Task EmploymentStatusChangesValidateTransitionsAndDatesAndRecordHistory()
    {
        var (db, repository, service) = await CreateAsync();
        await using var _ = db;

        var employee = await service.SaveAsync(null, Input("MOVE-S-01", firstName: "Sofia", lastName: "Status"), default);
        var firstDate = Today.AddDays(-3);
        var secondDate = Today.AddDays(-1);
        var actor1 = Guid.NewGuid();
        var personnelAction1 = Guid.NewGuid();

        var onLeave = await service.ChangeEmploymentStatusAsync(employee.Id,
            StatusRequest(OrganizationSeeder.OnLeaveStatusId, firstDate, "Approved leave.", employee.RowVersion, personnelAction1),
            actor1, default);
        Assert.Equal(OrganizationSeeder.OnLeaveStatusId, onLeave.EmploymentStatusId);
        Assert.Equal("On Leave", onLeave.EmploymentStatusName);

        var historyAfterFirst = await service.EmploymentHistoryAsync(employee.Id, default);
        Assert.Equal(2, historyAfterFirst.Count);
        var leaveHistory = historyAfterFirst[0];
        Assert.Equal(OrganizationSeeder.ActiveStatusId, leaveHistory.PreviousStatusId);
        Assert.Equal("Active", leaveHistory.PreviousStatusName);
        Assert.Equal(OrganizationSeeder.OnLeaveStatusId, leaveHistory.NewStatusId);
        Assert.Equal("On Leave", leaveHistory.NewStatusName);
        Assert.Equal(firstDate, leaveHistory.EffectiveDate);
        Assert.Equal("Approved leave.", leaveHistory.Reason);
        Assert.Equal(actor1, leaveHistory.ChangedByUserId);
        Assert.Equal(personnelAction1, leaveHistory.PersonnelActionId);
        Assert.Null(historyAfterFirst[1].PreviousStatusId);
        Assert.Equal(OrganizationSeeder.ActiveStatusId, historyAfterFirst[1].NewStatusId);

        var actor2 = Guid.NewGuid();
        var returned = await service.ChangeEmploymentStatusAsync(employee.Id,
            StatusRequest(OrganizationSeeder.ActiveStatusId, secondDate, "Returned from leave.", onLeave.RowVersion),
            actor2, default);
        Assert.Equal(OrganizationSeeder.ActiveStatusId, returned.EmploymentStatusId);
        Assert.Equal("Active", returned.EmploymentStatusName);

        var historyAfterSecond = await service.EmploymentHistoryAsync(employee.Id, default);
        Assert.Equal(3, historyAfterSecond.Count);
        var returnHistory = historyAfterSecond[0];
        Assert.Equal(OrganizationSeeder.OnLeaveStatusId, returnHistory.PreviousStatusId);
        Assert.Equal("On Leave", returnHistory.PreviousStatusName);
        Assert.Equal(OrganizationSeeder.ActiveStatusId, returnHistory.NewStatusId);
        Assert.Equal(secondDate, returnHistory.EffectiveDate);
        Assert.Equal(actor2, returnHistory.ChangedByUserId);
        Assert.Null(returnHistory.PersonnelActionId);

        // Same status, future date, date before latest history and unknown status are rejected.
        var current = (await repository.GetAsync(employee.Id, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeEmploymentStatusAsync(employee.Id,
            StatusRequest(OrganizationSeeder.ActiveStatusId, Today, "Same status.", returned.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeEmploymentStatusAsync(employee.Id,
            StatusRequest(OrganizationSeeder.OnLeaveStatusId, Today.AddDays(1), "Future date.", returned.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeEmploymentStatusAsync(employee.Id,
            StatusRequest(OrganizationSeeder.OnLeaveStatusId, Today.AddDays(-2), "Before latest history.", returned.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeEmploymentStatusAsync(employee.Id,
            StatusRequest(Guid.NewGuid(), Today, "Unknown status.", returned.RowVersion),
            Guid.NewGuid(), default));
        await Assert.ThrowsAsync<StaleRecordException>(() => service.ChangeEmploymentStatusAsync(employee.Id,
            StatusRequest(OrganizationSeeder.OnLeaveStatusId, Today, "Stale.", [1]),
            Guid.NewGuid(), default));

        Assert.Equal(OrganizationSeeder.ActiveStatusId, current.EmploymentStatusId);
        Assert.Equal(3, (await service.EmploymentHistoryAsync(employee.Id, default)).Count);

        // Disallowed transitions are rejected.
        var resigning = await service.SaveAsync(null, Input("MOVE-S-02"), default);
        var resigned = await service.ChangeEmploymentStatusAsync(resigning.Id,
            StatusRequest(OrganizationSeeder.ResignedStatusId, Today, "Resigned.", resigning.RowVersion),
            Guid.NewGuid(), default);
        Assert.Equal(OrganizationSeeder.ResignedStatusId, resigned.EmploymentStatusId);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeEmploymentStatusAsync(resigning.Id,
            StatusRequest(OrganizationSeeder.ActiveStatusId, Today, "Not allowed.", resigned.RowVersion),
            Guid.NewGuid(), default));

        // An effective date before the employment start is rejected.
        var newHire = await service.SaveAsync(null, Input("MOVE-S-03", currentEmploymentStartDate: Today), default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeEmploymentStatusAsync(newHire.Id,
            StatusRequest(OrganizationSeeder.OnLeaveStatusId, Today.AddDays(-1), "Before start.", newHire.RowVersion),
            Guid.NewGuid(), default));

        // Archived employees are read-only.
        var archived = await service.ArchiveAsync(employee.Id, returned.RowVersion, Guid.NewGuid(), default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeEmploymentStatusAsync(employee.Id,
            StatusRequest(OrganizationSeeder.OnLeaveStatusId, Today, "Archived.", archived.RowVersion),
            Guid.NewGuid(), default));
    }

    [Fact]
    public async Task LegacyRecordUpdatesSynchronizeMovementHistoryWhenValuesChange()
    {
        var (db, _, service) = await CreateAsync();
        await using var _ = db;

        var manager = await service.SaveAsync(null, Input("MOVE-L-MGR", firstName: "Mina", lastName: "Manager"), default);
        var registrationActor = Guid.NewGuid();
        var employee = await service.SaveAsync(null, Input("MOVE-L-01"), registrationActor, default);
        var actor = Guid.NewGuid();

        var renamed = await service.SaveAsync(employee.Id, Input("MOVE-L-01", firstName: "Renamed",
            rowVersion: employee.RowVersion), actor, default);
        Assert.Equal("Renamed", renamed.FirstName);
        Assert.Single(await service.AssignmentsAsync(employee.Id, default));
        Assert.Single(await service.EmploymentHistoryAsync(employee.Id, default));

        var transferActor = Guid.NewGuid();
        var moved = await service.SaveAsync(employee.Id, Input("MOVE-L-01", firstName: "Renamed",
            departmentId: OrganizationSeeder.AdminDepartmentId,
            positionId: OrganizationSeeder.ManagerPositionId,
            employmentTypeId: OrganizationSeeder.ContractualTypeId,
            reportsToEmployeeId: manager.Id, rowVersion: renamed.RowVersion), transferActor, default);
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, moved.DepartmentId);
        Assert.Equal(OrganizationSeeder.ManagerPositionId, moved.PositionId);
        Assert.Equal(OrganizationSeeder.ContractualTypeId, moved.EmploymentTypeId);
        Assert.Equal(manager.Id, moved.ReportsToEmployeeId);

        var afterMove = await service.AssignmentsAsync(employee.Id, default);
        Assert.Equal(2, afterMove.Count);
        Assert.Equal(1, afterMove.Count(a => a.IsCurrent));
        var current = afterMove[0];
        Assert.Equal(Today, current.EffectiveFrom);
        Assert.Null(current.EffectiveTo);
        Assert.Equal("Updated through the employee record.", current.Reason);
        Assert.Equal(transferActor, current.ChangedByUserId);
        Assert.Equal(OrganizationSeeder.AdminDepartmentId, current.DepartmentId);
        Assert.Equal(manager.Id, current.SupervisorEmployeeId);
        Assert.Equal("Mina Manager", current.SupervisorName);
        var previous = afterMove[1];
        Assert.Equal(new DateOnly(2020, 1, 1), previous.EffectiveFrom);
        Assert.Equal(Today.AddDays(-1), previous.EffectiveTo);
        Assert.Equal(registrationActor, previous.ChangedByUserId);
        Assert.False(previous.IsCurrent);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(employee.Id,
            Input("MOVE-L-01", firstName: "Renamed", departmentId: OrganizationSeeder.AdminDepartmentId,
                positionId: OrganizationSeeder.HrOfficerPositionId, employmentTypeId: OrganizationSeeder.ContractualTypeId,
                reportsToEmployeeId: manager.Id, rowVersion: moved.RowVersion), Guid.NewGuid(), default));
        Assert.Equal(current.Id, (await service.AssignmentsAsync(employee.Id, default))[0].Id);

        // Status changes add history without affecting assignments.
        var statusActor = Guid.NewGuid();
        var statusChanged = await service.SaveAsync(employee.Id, Input("MOVE-L-01", firstName: "Renamed",
            departmentId: OrganizationSeeder.AdminDepartmentId,
            positionId: OrganizationSeeder.ManagerPositionId,
            employmentTypeId: OrganizationSeeder.ContractualTypeId,
            reportsToEmployeeId: manager.Id,
            employmentStatusId: OrganizationSeeder.OnLeaveStatusId,
            rowVersion: moved.RowVersion), statusActor, default);
        Assert.Equal(OrganizationSeeder.OnLeaveStatusId, statusChanged.EmploymentStatusId);
        Assert.Equal(2, (await service.AssignmentsAsync(employee.Id, default)).Count);
        var statusHistory = await service.EmploymentHistoryAsync(employee.Id, default);
        Assert.Equal(2, statusHistory.Count);
        var leave = statusHistory[0];
        Assert.Equal(OrganizationSeeder.ActiveStatusId, leave.PreviousStatusId);
        Assert.Equal(OrganizationSeeder.OnLeaveStatusId, leave.NewStatusId);
        Assert.Equal(Today, leave.EffectiveDate);
        Assert.Equal("Updated through the employee record.", leave.Reason);
        Assert.Equal(statusActor, leave.ChangedByUserId);

        // A status-only change does not add or close assignment rows.
        var onLeave = await service.SaveAsync(employee.Id, Input("MOVE-L-01", firstName: "Renamed",
            departmentId: OrganizationSeeder.AdminDepartmentId,
            positionId: OrganizationSeeder.ManagerPositionId,
            employmentTypeId: OrganizationSeeder.ContractualTypeId,
            reportsToEmployeeId: manager.Id,
            employmentStatusId: OrganizationSeeder.ActiveStatusId,
            rowVersion: statusChanged.RowVersion), Guid.NewGuid(), default);
        Assert.Equal(OrganizationSeeder.ActiveStatusId, onLeave.EmploymentStatusId);
        Assert.Equal(2, (await service.AssignmentsAsync(employee.Id, default)).Count);
        Assert.Equal(3, (await service.EmploymentHistoryAsync(employee.Id, default)).Count);
    }

    [Fact]
    public async Task MovementReadsRespectEmployeeScope()
    {
        var (db, repository, globalService) = await CreateAsync();
        await using var _ = db;

        var manager = await globalService.SaveAsync(null, Input("MOVE-R-MGR", firstName: "Mina"), default);
        var hrEmployee = await globalService.SaveAsync(null, Input("MOVE-R-HR", firstName: "Hana"), default);
        var adminEmployee = await globalService.SaveAsync(null, Input("MOVE-R-ADM", firstName: "Adam",
            departmentId: OrganizationSeeder.AdminDepartmentId,
            positionId: OrganizationSeeder.HrOfficerPositionId), default);

        var resolver = new FixedScopeResolver(EmployeeReadScope.None);
        var scoped = new EmployeeService(repository, resolver);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => scoped.AssignmentsAsync(hrEmployee.Id, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scoped.EmploymentHistoryAsync(hrEmployee.Id, default));

        resolver.Scope = new EmployeeReadScope(false, hrEmployee.Id, IncludeOwn: true, false, []);
        Assert.Single(await scoped.AssignmentsAsync(hrEmployee.Id, default));
        Assert.Single(await scoped.EmploymentHistoryAsync(hrEmployee.Id, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scoped.AssignmentsAsync(adminEmployee.Id, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scoped.EmploymentHistoryAsync(adminEmployee.Id, default));

        resolver.Scope = new EmployeeReadScope(false, null, false, false, [OrganizationSeeder.AdminDepartmentId]);
        Assert.Single(await scoped.AssignmentsAsync(adminEmployee.Id, default));
        Assert.Single(await scoped.EmploymentHistoryAsync(adminEmployee.Id, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scoped.AssignmentsAsync(hrEmployee.Id, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scoped.EmploymentHistoryAsync(hrEmployee.Id, default));

        resolver.Scope = EmployeeReadScope.Global;
        Assert.Single(await scoped.AssignmentsAsync(manager.Id, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scoped.AssignmentsAsync(Guid.NewGuid(), default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scoped.EmploymentHistoryAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public void MovementEntitiesEnforceInvariants()
    {
        var valid = new EmployeeAssignment
        {
            EmployeeId = Guid.NewGuid(),
            DepartmentId = Guid.NewGuid(),
            PositionId = Guid.NewGuid(),
            EmploymentTypeId = Guid.NewGuid(),
            EffectiveFrom = new DateOnly(2023, 1, 1),
            Reason = "  Initial assignment.  "
        };
        valid.Validate();
        Assert.Equal("Initial assignment.", valid.Reason);
        Assert.True(valid.IsCurrent);
        valid.Close(new DateOnly(2023, 6, 30));
        Assert.False(valid.IsCurrent);
        Assert.Equal(new DateOnly(2023, 6, 30), valid.EffectiveTo);
        Assert.Throws<InvalidOperationException>(() => valid.Close(new DateOnly(2023, 7, 1)));
        var openAssignment = new EmployeeAssignment
        {
            EmployeeId = Guid.NewGuid(),
            DepartmentId = Guid.NewGuid(),
            PositionId = Guid.NewGuid(),
            EmploymentTypeId = Guid.NewGuid(),
            EffectiveFrom = new DateOnly(2023, 1, 1),
            Reason = "Open assignment."
        };
        Assert.Throws<ArgumentException>(() => openAssignment.Close(new DateOnly(2022, 12, 31)));

        var selfSupervisor = new EmployeeAssignment
        {
            EmployeeId = Guid.NewGuid(),
            DepartmentId = Guid.NewGuid(),
            PositionId = Guid.NewGuid(),
            EmploymentTypeId = Guid.NewGuid(),
            EffectiveFrom = new DateOnly(2023, 1, 1),
            Reason = "Self supervision."
        };
        selfSupervisor.SupervisorEmployeeId = selfSupervisor.EmployeeId;
        Assert.Throws<ArgumentException>(() => selfSupervisor.Validate());

        Assert.Throws<ArgumentException>(() => new EmployeeAssignment
        {
            EmployeeId = Guid.NewGuid(),
            DepartmentId = Guid.NewGuid(),
            PositionId = Guid.NewGuid(),
            EmploymentTypeId = Guid.NewGuid(),
            EffectiveFrom = new DateOnly(2023, 1, 1),
            Reason = "   "
        }.Validate());

        var statusA = Guid.NewGuid();
        var statusB = Guid.NewGuid();
        var history = new EmployeeEmploymentHistory
        {
            EmployeeId = Guid.NewGuid(),
            PreviousStatusId = statusA,
            NewStatusId = statusB,
            EffectiveDate = new DateOnly(2023, 2, 1),
            Reason = "  Status change.  "
        };
        history.Validate();
        Assert.Equal("Status change.", history.Reason);
        Assert.Throws<ArgumentException>(() => new EmployeeEmploymentHistory
        {
            EmployeeId = Guid.NewGuid(),
            PreviousStatusId = statusA,
            NewStatusId = statusA,
            EffectiveDate = new DateOnly(2023, 2, 1),
            Reason = "Same status."
        }.Validate());
        Assert.Throws<ArgumentException>(() => new EmployeeEmploymentHistory
        {
            EmployeeId = Guid.NewGuid(),
            NewStatusId = statusB,
            EffectiveDate = new DateOnly(2023, 2, 1),
            Reason = new string('r', 501)
        }.Validate());
    }
}
