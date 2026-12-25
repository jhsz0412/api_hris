using Microsoft.EntityFrameworkCore;
using Organization.Application.DTOs;
using Organization.Application.Services;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class EmploymentReferenceTests
{
    private static EmploymentTypeRequest TypeInput(string code, string name, string? description = null,
        bool active = true, int sortOrder = 0, byte[]? rowVersion = null) => new()
    {
        Code = code,
        Name = name,
        Description = description,
        IsActive = active,
        SortOrder = sortOrder,
        RowVersion = rowVersion
    };

    private static EmploymentStatusRequest StatusInput(string code, string name, string? description = null,
        bool allowsAccess = false, bool active = true, int sortOrder = 0, Guid[]? transitions = null,
        byte[]? rowVersion = null) => new()
    {
        Code = code,
        Name = name,
        Description = description,
        AllowsAccess = allowsAccess,
        IsActive = active,
        SortOrder = sortOrder,
        AllowedTransitionIds = transitions ?? [],
        RowVersion = rowVersion
    };

    private static async Task<(OrganizationDbContext Db, OrganizationRepository Repository,
        EmploymentTypeService Types, EmploymentStatusService Statuses, EmployeeService Employees)> CreateAsync()
    {
        var db = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await new OrganizationSeeder(db).SeedAsync();
        var repository = new OrganizationRepository(db);
        return (db, repository, new EmploymentTypeService(repository), new EmploymentStatusService(repository),
            new EmployeeService(repository));
    }

    private static EmployeeRequest EmployeeInput(Guid departmentId, Guid positionId, Guid typeId, Guid statusId,
        string number = "REF-01", string? preferredName = null, bool separated = false, byte[]? rowVersion = null) => new()
    {
        EmployeeNumber = number,
        FirstName = "Test",
        PreferredName = preferredName,
        LastName = "Employee",
        DepartmentId = departmentId,
        PositionId = positionId,
        EmploymentTypeId = typeId,
        EmploymentStatusId = statusId,
        OriginalHireDate = new DateOnly(2020, 1, 1),
        CurrentEmploymentStartDate = new DateOnly(2020, 1, 1),
        SeparationDate = separated ? new DateOnly(2021, 1, 1) : null,
        RowVersion = rowVersion
    };

    [Fact]
    public async Task SeedsTypesStatusesTransitionsAndCounts()
    {
        var (db, _, types, statuses, _) = await CreateAsync();
        await using var _ = db;

        var seededTypes = await types.ListAsync(default);
        Assert.Equal(new[]
        {
            "PERMANENT", "CONTRACTUAL", "PROBATIONARY", "CASUAL", "JOB-ORDER", "CONTRACT-OF-SERVICE"
        }, seededTypes.Select(t => t.Code).ToArray());
        Assert.All(seededTypes, t => Assert.True(t.IsActive));
        var permanent = seededTypes.Single(t => t.Code == "PERMANENT");
        Assert.Equal("Permanent", permanent.Name);
        Assert.Equal("Regular open-ended employment.", permanent.Description);
        Assert.Equal(1, permanent.SortOrder);
        Assert.Equal(1, permanent.ActiveEmployeeCount);
        Assert.Equal(1, permanent.EmployeeCount);

        var seededStatuses = await statuses.ListAsync(default);
        Assert.Equal(new[]
        {
            "ACTIVE", "INACTIVE", "SUSPENDED", "ON-LEAVE", "RESIGNED", "RETIRED", "TERMINATED", "SEPARATED"
        }, seededStatuses.Select(s => s.Code).ToArray());
        var active = seededStatuses.Single(s => s.Code == "ACTIVE");
        Assert.True(active.AllowsAccess);
        Assert.Equal(1, active.EmployeeCount);
        Assert.Contains(OrganizationSeeder.ResignedStatusId, active.AllowedTransitionIds);
        Assert.DoesNotContain(active.Id, active.AllowedTransitionIds);
        var separatedStatus = seededStatuses.Single(s => s.Code == "SEPARATED");
        Assert.False(separatedStatus.AllowsAccess);
        Assert.Empty(separatedStatus.AllowedTransitionIds);
        Assert.Equal(25, await db.EmploymentStatusTransitions.CountAsync());
    }

    [Fact]
    public async Task EmploymentTypesValidateUniquenessConcurrencyAndStatusRules()
    {
        var (db, _, types, statuses, employees) = await CreateAsync();
        await using var _ = db;

        var created = await types.SaveAsync(null, TypeInput(" part-time ", "  Part Time  ",
            "  Reduced hours.  ", sortOrder: 7), default);
        Assert.Equal("part-time", created.Code);
        Assert.Equal("Part Time", created.Name);
        Assert.Equal("Reduced hours.", created.Description);
        Assert.Equal(7, created.SortOrder);
        Assert.True(created.IsActive);
        Assert.Equal(0, created.EmployeeCount);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            types.SaveAsync(null, TypeInput("PART-TIME", "Other"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            types.SaveAsync(null, TypeInput("OTHER", "part time"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            types.SaveAsync(null, TypeInput("BAD CODE", "Bad Code"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            types.SaveAsync(null, TypeInput("-BAD", "Bad Code"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            types.SaveAsync(null, TypeInput("BLANK", "   "), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            types.SaveAsync(null, TypeInput(new string('X', 31), "Too Long"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            types.SaveAsync(null, TypeInput("TOOLONG", "Toolong", new string('d', 501)), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            types.SaveAsync(null, TypeInput("NEGATIVE", "Negative", sortOrder: -1), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            types.SaveAsync(null, TypeInput("HUGE", "Huge", sortOrder: 100001), default));

        await Assert.ThrowsAsync<StaleRecordException>(() =>
            types.SaveAsync(created.Id, TypeInput("part-time", "Part Time", rowVersion: [1]), default));
        var updated = await types.SaveAsync(created.Id, TypeInput("PART-TIME", "Part Time",
            "Hourly work.", sortOrder: 9, rowVersion: created.RowVersion), default);
        Assert.Equal("Hourly work.", updated.Description);
        Assert.Equal(9, updated.SortOrder);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => types.GetAsync(Guid.NewGuid(), default));
        await Assert.ThrowsAsync<StaleRecordException>(() =>
            types.SetStatusAsync(created.Id, new EmploymentTypeStatusRequest(false, [1]), default));
        var inactive = await types.SetStatusAsync(created.Id,
            new EmploymentTypeStatusRequest(false, updated.RowVersion), default);
        Assert.False(inactive.IsActive);
        var unchanged = await types.SetStatusAsync(created.Id,
            new EmploymentTypeStatusRequest(false, inactive.RowVersion), default);
        Assert.False(unchanged.IsActive);
        var reactivated = await types.SetStatusAsync(created.Id,
            new EmploymentTypeStatusRequest(true, inactive.RowVersion), default);
        Assert.True(reactivated.IsActive);

        // Active employees block deactivation through both the status endpoint and full updates.
        var permanent = (await types.ListAsync(default)).Single(t => t.Id == OrganizationSeeder.PermanentTypeId);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            types.SetStatusAsync(permanent.Id, new EmploymentTypeStatusRequest(false, permanent.RowVersion), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            types.SaveAsync(permanent.Id, TypeInput("PERMANENT", "Permanent", active: false,
                sortOrder: permanent.SortOrder, rowVersion: permanent.RowVersion), default));

        // Retire the default employee so the reference can no longer block deactivation.
        var defaultEmployee = await db.Employees.SingleAsync(e => e.Id == OrganizationSeeder.DefaultEmployeeId);
        await employees.ArchiveAsync(defaultEmployee.Id, defaultEmployee.RowVersion, Guid.NewGuid(), default);
        var retired = await types.SetStatusAsync(permanent.Id,
            new EmploymentTypeStatusRequest(false, permanent.RowVersion), default);
        Assert.False(retired.IsActive);
        Assert.Equal(0, retired.ActiveEmployeeCount);
        Assert.Equal(0, retired.EmployeeCount);
        // Archived employees still preserve historical references and block deletion.
        await Assert.ThrowsAsync<InvalidOperationException>(() => types.DeleteAsync(permanent.Id, default));

        // Unreferenced records can be deleted.
        await types.DeleteAsync(created.Id, default);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => types.GetAsync(created.Id, default));

        var activeStatus = (await statuses.ListAsync(default)).Single(s => s.Code == "ACTIVE");
        Assert.True(activeStatus.IsActive);
    }

    [Fact]
    public async Task EmploymentStatusesValidateTransitionsUniquenessAndReferenceRules()
    {
        var (db, _, _, statuses, employees) = await CreateAsync();
        await using var _ = db;

        var floating = await statuses.SaveAsync(null, StatusInput("FLOATING", "Floating",
            "Temporarily unassigned.", sortOrder: 9), default);
        Assert.Equal("FLOATING", floating.Code);
        Assert.False(floating.AllowsAccess);
        Assert.Empty(floating.AllowedTransitionIds);

        var created = await statuses.SaveAsync(null, StatusInput("sabbatical", "Sabbatical",
            "Long-term leave.", allowsAccess: true, sortOrder: 10,
            transitions: [OrganizationSeeder.ActiveStatusId, OrganizationSeeder.OnLeaveStatusId]), default);
        Assert.Equal("sabbatical", created.Code);
        Assert.Equal(new[] { OrganizationSeeder.ActiveStatusId, OrganizationSeeder.OnLeaveStatusId },
            created.AllowedTransitionIds);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            statuses.SaveAsync(null, StatusInput("SABBATICAL", "Other"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            statuses.SaveAsync(null, StatusInput("OTHER", "sabbatical"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            statuses.SaveAsync(null, StatusInput("BAD CODE", "Bad Code"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            statuses.SaveAsync(null, StatusInput("BLANK", "   "), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            statuses.SaveAsync(null, StatusInput("UNKNOWN", "Unknown", transitions: [Guid.NewGuid()]), default));

        // Reject self-transitions with the real id of an existing status.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            statuses.SaveAsync(floating.Id, StatusInput("FLOATING", "Floating", sortOrder: 9,
                transitions: [floating.Id], rowVersion: floating.RowVersion), default));

        await Assert.ThrowsAsync<StaleRecordException>(() =>
            statuses.SaveAsync(created.Id, StatusInput("sabbatical", "Sabbatical", rowVersion: [1]), default));
        var updated = await statuses.SaveAsync(created.Id, StatusInput("SABBATICAL", "Sabbatical",
            "Approved long-term leave.", allowsAccess: true, sortOrder: 11,
            transitions: [OrganizationSeeder.ActiveStatusId], rowVersion: created.RowVersion), default);
        Assert.Equal("Approved long-term leave.", updated.Description);
        Assert.Equal(11, updated.SortOrder);
        Assert.Equal(new[] { OrganizationSeeder.ActiveStatusId }, updated.AllowedTransitionIds);

        // A status used by an active employee cannot be deactivated.
        var active = (await statuses.ListAsync(default)).Single(s => s.Id == OrganizationSeeder.ActiveStatusId);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            statuses.SetStatusAsync(active.Id, new EmploymentStatusStateRequest(false, active.RowVersion), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            statuses.SaveAsync(active.Id, StatusInput("ACTIVE", "Active", allowsAccess: true, active: false,
                sortOrder: active.SortOrder, rowVersion: active.RowVersion), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => statuses.DeleteAsync(active.Id, default));

        await Assert.ThrowsAsync<StaleRecordException>(() =>
            statuses.SetStatusAsync(floating.Id, new EmploymentStatusStateRequest(false, [1]), default));
        var inactive = await statuses.SetStatusAsync(floating.Id,
            new EmploymentStatusStateRequest(false, floating.RowVersion), default);
        Assert.False(inactive.IsActive);
        var activeAgain = await statuses.SetStatusAsync(floating.Id,
            new EmploymentStatusStateRequest(true, inactive.RowVersion), default);
        Assert.True(activeAgain.IsActive);

        // Unreferenced statuses can be deleted together with their transition rows.
        await statuses.DeleteAsync(created.Id, default);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => statuses.GetAsync(created.Id, default));
        Assert.False(await db.EmploymentStatusTransitions.AnyAsync(t =>
            t.FromStatusId == created.Id || t.ToStatusId == created.Id));

        // Archived employees still block deletion, but no longer count as active.
        var defaultEmployee = await db.Employees.SingleAsync(e => e.Id == OrganizationSeeder.DefaultEmployeeId);
        await employees.ArchiveAsync(defaultEmployee.Id, defaultEmployee.RowVersion, Guid.NewGuid(), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => statuses.DeleteAsync(active.Id, default));
        var retired = await statuses.SetStatusAsync(active.Id,
            new EmploymentStatusStateRequest(false, active.RowVersion), default);
        Assert.False(retired.IsActive);
    }

    [Fact]
    public async Task EmployeeAssignmentEnforcesActiveReferencesAndAllowedTransitions()
    {
        var (db, repository, types, statuses, employees) = await CreateAsync();
        await using var _ = db;

        var inactiveType = await types.SaveAsync(null, TypeInput("INACTIVE-TYPE", "Inactive Type",
            active: false, sortOrder: 10), default);
        var inactiveStatus = await statuses.SaveAsync(null, StatusInput("INACTIVE-STATUS", "Inactive Status",
            active: false, sortOrder: 10), default);
        var floating = await statuses.SaveAsync(null, StatusInput("FLOATING", "Floating",
            allowsAccess: false, sortOrder: 11), default);
        var contract = await types.SaveAsync(null, TypeInput("CONTRACT", "Contract", sortOrder: 12), default);

        // Employee records require active employment types and statuses.
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(null,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                inactiveType.Id, OrganizationSeeder.ActiveStatusId), default));
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(null,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, inactiveStatus.Id), default));

        var employee = await employees.SaveAsync(null,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, OrganizationSeeder.ActiveStatusId, "REF-01"), default);
        Assert.Equal("Permanent", employee.EmploymentTypeName);
        Assert.Equal("Active", employee.EmploymentStatusName);

        // Active -> Floating is not an allowed transition.
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(employee.Id,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, floating.Id, "REF-01", rowVersion: employee.RowVersion), default));
        db.ChangeTracker.Clear();

        // Active -> Resigned is allowed. Resigned does not allow access, so it can be deactivated while held.
        var resigned = await employees.SaveAsync(employee.Id,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, OrganizationSeeder.ResignedStatusId, "REF-01",
                rowVersion: employee.RowVersion), default);
        Assert.Equal("Resigned", resigned.EmploymentStatusName);
        var resignedStatus = (await statuses.ListAsync(default)).Single(s => s.Id == OrganizationSeeder.ResignedStatusId);
        Assert.Equal(1, resignedStatus.EmployeeCount);
        var resignedOff = await statuses.SetStatusAsync(resignedStatus.Id,
            new EmploymentStatusStateRequest(false, resignedStatus.RowVersion), default);
        Assert.False(resignedOff.IsActive);

        // Existing employees keep inactive references and can edit other fields without changing them.
        var preserved = await employees.SaveAsync(employee.Id,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, OrganizationSeeder.ResignedStatusId, "REF-01",
                preferredName: "Historic", rowVersion: resigned.RowVersion), default);
        Assert.Equal("Historic", preserved.PreferredName);

        // Changing onto an inactive status or inactive type is rejected.
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(employee.Id,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                OrganizationSeeder.PermanentTypeId, inactiveStatus.Id, "REF-01",
                rowVersion: preserved.RowVersion), default));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<ArgumentException>(() => employees.SaveAsync(employee.Id,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                inactiveType.Id, OrganizationSeeder.ResignedStatusId, "REF-01",
                rowVersion: preserved.RowVersion), default));
        db.ChangeTracker.Clear();

        // Moving to another active type succeeds, and the old type can then be deactivated because
        // the employee's inactive status does not count as an active employee.
        var moved = await employees.SaveAsync(employee.Id,
            EmployeeInput(OrganizationSeeder.HrDepartmentId, OrganizationSeeder.HrOfficerPositionId,
                contract.Id, OrganizationSeeder.ResignedStatusId, "REF-01",
                rowVersion: preserved.RowVersion), default);
        Assert.Equal("Contract", moved.EmploymentTypeName);
        var contractState = (await types.ListAsync(default)).Single(t => t.Id == contract.Id);
        Assert.Equal(0, contractState.ActiveEmployeeCount);
        Assert.Equal(1, contractState.EmployeeCount);
        var contractOff = await types.SetStatusAsync(contract.Id,
            new EmploymentTypeStatusRequest(false, contractState.RowVersion), default);
        Assert.False(contractOff.IsActive);
    }
}
