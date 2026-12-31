using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure;
using Approvals.Infrastructure.Persistence;
using Leave.Application;
using Leave.Infrastructure;
using Leave.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;
using Scheduling.Application;
using Scheduling.Domain;
using Scheduling.Infrastructure;

namespace HrisSys.IntegrationTests;

public sealed class SchedulingShiftSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task ShiftEditsPreservePriorRevisionsAndRejectStaleAndCrossCompanyWrites()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_SchedulingTest_"
            + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOrganizationInfrastructure(config);
        services.AddSchedulingInfrastructure(config);
        var overtime = new TestOvertimeCheck();
        services.AddSingleton<IScheduleOvertimeCheck>(overtime);
        services.AddLeaveInfrastructure(config);
        services.AddApprovalsInfrastructure(config);
        services.AddScheduleChangeIntegration<TestScope>();
        services.AddLeaveApprovalIntegration<TestScope>();
        var clock = new SchedulingClock();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<LostScheduleReceipt>();
        services.AddScoped<ApprovalConsumerService>();
        services.AddScoped<IApprovalConsumerService, InterruptScheduleReceipt>();
        services.AddScoped<TestScope>();
        services.AddScoped<ICompanyContext>(sp => sp.GetRequiredService<TestScope>());
        services.AddScoped<ISchedulingAccess>(sp => sp.GetRequiredService<TestScope>());
        services.AddScoped<IApprovalAccess>(sp => sp.GetRequiredService<TestScope>());
        services.AddScoped<IApprovalExecutionAccess>(sp => sp.GetRequiredService<TestScope>());
        services.AddScoped<ILeaveAccess>(sp => sp.GetRequiredService<TestScope>());
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var organization = sp.GetRequiredService<OrganizationDbContext>();
        var database = sp.GetRequiredService<SchedulingDbContext>();
        await using var legacy = new LeaveDbContext(new DbContextOptionsBuilder<LeaveDbContext>().UseSqlServer(connection).Options);

        try
        {
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            var second = new Company { Code = "OTHER", LegalName = "Other Company", DisplayName = "Other Company" };
            using (organization.BeginSetupScope())
            {
                organization.Companies.Add(second);
                await organization.SaveChangesAsync();
            }
            await legacy.Database.MigrateAsync();
            var approvals = sp.GetRequiredService<ApprovalsDbContext>();
            await approvals.Database.MigrateAsync();
            legacy.CompanyWorkweeks.Add(Leave.Domain.CompanyWorkweek.Default(Company.DefaultId));
            var oldHoliday = new Leave.Domain.LeaveHoliday { CompanyId = Company.DefaultId, Date = new(2027, 3, 1), Name = "Legacy holiday" };
            legacy.LeaveHolidays.Add(oldHoliday);
            await legacy.SaveChangesAsync();
            await database.GetService<IMigrator>().MigrateAsync("20261228034417_AddScheduleChangeApplications");
            var legacyRevision = Guid.NewGuid();
            await database.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [Scheduling].[ShiftDefinitions]
                    ([Id], [CompanyId], [ShiftId], [Version], [Code], [Name], [StartTime], [EndTime],
                    [EndDayOffset], [IsActive], [IsCurrent], [CreatedAtUtc])
                VALUES ({legacyRevision}, {Company.DefaultId}, {legacyRevision}, 1, 'LEGACY', 'Legacy night shift',
                    '22:00', '06:00', 1, 1, 1, SYSUTCDATETIME());
                """);
            await database.Database.MigrateAsync();
            var legacyShift = await database.Shifts.Include(shift => shift.Segments)
                .SingleAsync(shift => shift.Id == legacyRevision);
            var legacySegment = Assert.Single(legacyShift.Segments);
            Assert.Equal(1320, legacySegment.StartMinute);
            Assert.Equal(1800, legacySegment.EndMinute);
            Assert.Equal(SchedulingMode.Fixed, legacyShift.SchedulingMode);
            Assert.Equal(0, legacyShift.LatestTimeOutDayOffset);
            var configurationService = sp.GetRequiredService<ICompanyCalendarConfiguration>();
            var migrated = await configurationService.ReadAsync(Company.DefaultId, default);
            Assert.True(migrated.Workweek!.Days.Monday);
            Assert.Equal(oldHoliday.Id, Assert.Single(migrated.Holidays).Id);
            var service = sp.GetRequiredService<ShiftService>();
            var input = new ShiftInput("night", "Night shift", new(22, 0), new(6, 0), 1, true, [new(120, 150, false)], null);
            var created = await service.SaveAsync(null, input, default);
            var updated = await service.SaveAsync(created.Id, input with { EndTime = new(5, 0), RowVersion = created.RowVersion }, default);
            Assert.Equal(2, updated.Version);
            Assert.Equal(390, updated.ExpectedMinutes);
            Assert.Equal(new TimeOnly(6, 0), (await database.Shifts.SingleAsync(shift => shift.Id == created.RevisionId)).EndTime);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(created.Id, input with { RowVersion = created.RowVersion }, default));
            Assert.Equal(390, (await service.ResolveAsync(created.Id, new(2027, 1, 4), default)).ExpectedMinutes);

            var patterns = sp.GetRequiredService<PatternService>();
            var inputPattern = new PatternInput("ROT", "Rotation", SchedulePatternKind.Rotating, 2, true,
                [new(1, updated.RevisionId, false), new(2, null, true)], null);
            var pattern = await patterns.SaveAsync(null, inputPattern, default);
            var anchor = new DateOnly(2027, 1, 5);
            var preview = await patterns.PreviewAsync(pattern.Id, anchor, anchor.AddDays(-1), anchor.AddDays(2), default);
            Assert.Equal(new[] { true, false, true, false }, preview.Select(day => day.IsRest));
            Assert.Equal(anchor.AddDays(1), DateOnly.FromDateTime(preview[1].Shift!.Interval.End.Date));
            var latest = await service.SaveAsync(created.Id, input with { EndTime = new(4, 0), RowVersion = updated.RowVersion }, default);
            Assert.Equal(390, Assert.Single(await patterns.PreviewAsync(pattern.Id, anchor, anchor, anchor, default)).Shift!.ExpectedMinutes);
            var revised = await patterns.SaveAsync(pattern.Id, inputPattern with
                { Days = [new(1, latest.RevisionId, false), new(2, null, true)], RowVersion = pattern.RowVersion }, default);
            Assert.Equal(2, revised.Version);
            Assert.Equal(updated.RevisionId, (await database.Patterns.Include(row => row.Days).SingleAsync(row => row.Id == pattern.RevisionId)).Days[0].ShiftRevisionId);

            var linePattern = await patterns.SaveAsync(null, new PatternInput("LINES", "Line pattern", SchedulePatternKind.Rotating, 2, true,
                [new(1, latest.RevisionId, false, "Night desk", "Lobby", new(23, 0), new(3, 0), 1),
                 new(2, null, true, "Rest day", "Off-site")], null, "Weekend night coverage"), default);
            Assert.Equal("Weekend night coverage", linePattern.Description);
            Assert.Equal("Night desk", linePattern.Days[0].LineName);
            Assert.Equal("Lobby", linePattern.Days[0].Location);
            var linePreview = await patterns.PreviewAsync(linePattern.Id, anchor, anchor, anchor.AddDays(1), default);
            Assert.Equal("Night desk", linePreview[0].ShiftName);
            Assert.Equal("Lobby", linePreview[0].Location);
            Assert.True(linePreview[0].IsTimeOverridden);
            var lineShift = linePreview[0].Shift!;
            Assert.Equal(new TimeOnly(23, 0), TimeOnly.FromDateTime(lineShift.Interval.Start.DateTime));
            Assert.Equal(new TimeOnly(3, 0), TimeOnly.FromDateTime(lineShift.Interval.End.DateTime));
            Assert.Equal(210, lineShift.ExpectedMinutes);
            Assert.True(linePreview[1].IsRest);
            Assert.Equal("Rest day", linePreview[1].LineName);
            var storedLine = (await database.Patterns.Include(row => row.Days).SingleAsync(row => row.Id == linePattern.RevisionId))
                .Days.Single(day => day.DayNumber == 1);
            Assert.Equal(latest.Code, storedLine.ShiftCodeSnapshot);
            Assert.Equal(latest.Name, storedLine.ShiftNameSnapshot);
            Assert.Equal(latest.ShiftType, storedLine.ShiftTypeSnapshot);
            Assert.Equal(latest.SchedulingMode, storedLine.SchedulingModeSnapshot);
            Assert.Null((await database.Patterns.Include(row => row.Days).SingleAsync(row => row.Id == linePattern.RevisionId))
                .Days.Single(day => day.DayNumber == 2).ShiftCodeSnapshot);
            await Assert.ThrowsAsync<ArgumentException>(() => patterns.SaveAsync(null, new PatternInput("BADO", "Bad override", SchedulePatternKind.Rotating, 1, true,
                [new(1, latest.RevisionId, false, null, null, new(10, 0), new(12, 15), 0)], null), default));

            var schedules = sp.GetRequiredService<EmployeeScheduleService>();
            var employee = OrganizationSeeder.DefaultEmployeeId;
            var targets = await schedules.PreviewTargetsAsync(new(null, OrganizationSeeder.AdminDepartmentId), default);
            Assert.Equal(employee, Assert.Single(targets).Id);
            var assignment = new ScheduleAssignmentInput([employee], revised.RevisionId, anchor, anchor, anchor.AddDays(1), null);
            await schedules.SaveAsync(null, assignment, default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => schedules.SaveAsync(null, assignment, default));
            var publish = new SchedulePublishInput([employee], anchor, anchor.AddDays(1));
            var plan = await schedules.PublishAsync(publish, true, default);
            Assert.Empty(plan.Errors);
            Assert.All(plan.Days, day => Assert.False(day.IsPublished));
            Assert.Equal(2, (await schedules.PublishAsync(publish, false, default)).Created);
            Assert.Equal(0, (await schedules.PublishAsync(publish, false, default)).Created);
            var calendar = sp.GetRequiredService<IEmployeeScheduleCalendar>();
            var days = await calendar.ReadAsync(Company.DefaultId, employee, anchor, anchor.AddDays(2), default);
            Assert.Equal(new[] { ScheduleDayStatus.Working, ScheduleDayStatus.Rest, ScheduleDayStatus.Missing }, days.Select(day => day.Status));
            Assert.Equal(latest.RevisionId, days[0].ShiftRevisionId);
            Assert.True(Assert.Single(await calendar.ReadAsync(Company.DefaultId, employee, anchor.AddDays(-1), anchor.AddDays(-1), default)).IsLegacy);
            var longShift = await service.SaveAsync(null, input with { Code = "LONG", StartTime = new(23, 30), EndTime = new(23, 0) }, default);
            var longPattern = await patterns.SaveAsync(null,
                new("LONG", "Long rotation", SchedulePatternKind.Rotating, 1, true, [new(1, longShift.RevisionId, false)], null), default);
            var previous = anchor.AddDays(-1);
            await schedules.SaveAsync(null, new([employee], longPattern.RevisionId, previous, previous, previous, null), default);
            var conflict = new SchedulePublishInput([employee], previous, previous);
            Assert.Contains("overlapping", Assert.Single((await schedules.PublishAsync(conflict, true, default)).Errors));
            await Assert.ThrowsAsync<InvalidOperationException>(() => schedules.PublishAsync(conflict, false, default));
            await configurationService.SaveHolidayAsync(Company.DefaultId, null, anchor, "Company holiday", null, default);
            var holiday = Assert.Single(await calendar.ReadAsync(Company.DefaultId, employee, anchor, anchor, default));
            Assert.Equal(ScheduleDayStatus.Holiday, holiday.Status);
            Assert.Empty(holiday.WorkingIntervals!);
            Assert.NotNull((await database.PublishedDays.SingleAsync(day => day.Id == days[0].RevisionId)).StartsAt);

            var workflowService = sp.GetRequiredService<ApprovalWorkflowService>();
            var workflow = await workflowService.SaveAsync(null, new("CHANGE_SCHEDULE", "CHANGE", "Review change", ApprovalMode.Sequential, 1,
                ApprovalCoverageMode.AllEmployees, anchor.AddDays(-30), null,
                [new(1, "Supervisor", ApprovalCompletionRule.AnyOne, [employee], true)], [], null), default);
            await workflowService.SetStatusAsync(workflow.Workflow.Id, new(true, workflow.RowVersion), default);
            var changes = sp.GetRequiredService<ScheduleChangeService>();
            var day = anchor.AddDays(1);
            var changeInput = new ScheduleChangeInput(employee, day, days[1].RevisionId!.Value, updated.RevisionId, false, "Coverage", null);
            await Assert.ThrowsAsync<ScheduleChangeConflictException>(() => changes.PreviewAsync(changeInput, false, default));
            changeInput = changeInput with { ShiftRevisionId = created.RevisionId };
            await Assert.ThrowsAsync<ScheduleChangeConflictException>(() => changes.PreviewAsync(changeInput, false, default));
            changeInput = changeInput with { ShiftRevisionId = latest.RevisionId };
            var draft = await changes.SaveAsync(null, changeInput, false, default);
            sp.GetRequiredService<LostScheduleReceipt>().Interrupt = true;
            var submitted = await changes.SubmitAsync(draft.Id, new(draft.RowVersion), default);
            Assert.Equal("SubmissionPending", submitted.ApprovalStatus);
            clock.Advance(TimeSpan.FromMinutes(1));
            await sp.GetRequiredService<ScheduleChangeProcessor>().ProcessAsync(Company.DefaultId, draft.Id, default);
            submitted = (await changes.DetailsAsync(draft.Id, default)).Application;
            Assert.Equal("Pending", submitted.ApprovalStatus);
            Assert.Equal(1, await approvals.Requests.CountAsync(row => row.SourceRecordId == draft.Id));
            var request = await approvals.Requests.AsNoTracking().Include(row => row.Levels).ThenInclude(level => level.Tasks)
                .SingleAsync(row => row.Id == submitted.ApprovalRequestId);
            var decision = sp.GetRequiredService<ApprovalTaskService>();
            var decisionTask = request.Levels[0].Tasks[0].Id;
            await decision.DecideAsync(request.Id, decisionTask, ApprovalDecision.Approve, null, default);
            Assert.Equal(1, await sp.GetRequiredService<ApprovalOutcomeDispatcher>().DispatchAsync(default));
            var applied = (await changes.DetailsAsync(draft.Id, default)).Application;
            Assert.Equal("Approved", applied.ApprovalStatus);
            Assert.Equal("Applied", applied.ApplicationStatus);
            Assert.Equal(2, await database.PublishedDays.CountAsync(item => item.WorkDate == day));

            var originalDay = applied.AppliedRevisionId!.Value;
            var rest = changeInput with { OriginalRevisionId = originalDay, ShiftRevisionId = null, IsRest = true };
            var stale = await changes.SaveAsync(null, rest, false, default);
            var queued = await changes.SubmitAsync(stale.Id, new(stale.RowVersion), default);
            var direct = await changes.SaveAsync(null, rest with { Reason = "HR coverage change" }, true, default);
            var staleRequest = await approvals.Requests.AsNoTracking().Include(row => row.Levels).ThenInclude(level => level.Tasks)
                .SingleAsync(row => row.Id == queued.ApprovalRequestId);
            await decision.DecideAsync(staleRequest.Id, staleRequest.Levels[0].Tasks[0].Id, ApprovalDecision.Approve, null, default);
            Assert.Equal(1, await sp.GetRequiredService<ApprovalOutcomeDispatcher>().DispatchAsync(default));
            var conflicted = (await changes.DetailsAsync(stale.Id, default)).Application;
            Assert.Equal("Approved", conflicted.ApprovalStatus);
            Assert.Equal("Conflict", conflicted.ApplicationStatus);
            Assert.Equal(direct.AppliedRevisionId, Assert.Single(await calendar.ReadPublishedAsync(Company.DefaultId, employee, day, day, default)).RevisionId);
            var racing = await changes.SaveAsync(null, changeInput with { OriginalRevisionId = direct.AppliedRevisionId!.Value }, false, default);
            var pendingChange = await changes.SubmitAsync(racing.Id, new(racing.RowVersion), default);
            var competingRequest = await approvals.Requests.AsNoTracking().Include(row => row.Levels).ThenInclude(level => level.Tasks)
                .SingleAsync(row => row.Id == pendingChange.ApprovalRequestId);
            async Task<bool> ActAsync(bool cancel)
            {
                await using var action = provider.CreateAsyncScope();
                try
                {
                    if (cancel) await action.ServiceProvider.GetRequiredService<ScheduleChangeService>().CancelAsync(racing.Id, default);
                    else await action.ServiceProvider.GetRequiredService<ApprovalTaskService>().DecideAsync(competingRequest.Id,
                        competingRequest.Levels[0].Tasks[0].Id, ApprovalDecision.Approve, null, default);
                    return true;
                }
                catch (InvalidOperationException) { return false; }
            }
            var outcomes = await Task.WhenAll(ActAsync(true), ActAsync(false));
            Assert.Single(outcomes, result => result);
            Assert.Equal(1, await sp.GetRequiredService<ApprovalOutcomeDispatcher>().DispatchAsync(default));
            Assert.Equal(outcomes[0] ? "Cancelled" : "Approved", (await changes.DetailsAsync(racing.Id, default)).Application.ApprovalStatus);

            var overnight = anchor.AddDays(7);
            await schedules.SaveAsync(null, new([employee], revised.RevisionId, overnight, overnight, overnight, null), default);
            var publishedLeaveDay = Assert.Single((await schedules.PublishAsync(new([employee], overnight, overnight), false, default)).Days);
            var leaveType = await sp.GetRequiredService<LeavePolicyService>().SaveAsync(null,
                new("PERSONAL", "Personal leave", null, false, false, false, 0, null, true, true, null, null,
                    new(AllowHourly: true)), default);
            await sp.GetRequiredService<LeaveBalanceService>().SavePeriodAsync(null, new(leaveType.Id, "Period", overnight, overnight.AddDays(5), null), default);
            var leaveDrafts = sp.GetRequiredService<LeaveApplicationService>();
            var leaveInput = new LeaveDraftInput(leaveType.Id, null, overnight, overnight,
                [new(overnight, Leave.Domain.LeaveDayPortion.Afternoon)], "Half of overnight shift", null);
            var leaveDraft = await leaveDrafts.SaveAsync(null, leaveInput, default);
            var coverage = Assert.Single(leaveDraft.Days);
            Assert.Equal(0.5m, coverage.Days);
            Assert.Equal(165, coverage.CoveredIntervals!.Sum(item => (item.End - item.Start).TotalMinutes));
            Assert.All(coverage.CoveredIntervals!, item => Assert.Equal(overnight.AddDays(1), DateOnly.FromDateTime(item.End.Date)));
            Assert.Equal(publishedLeaveDay.RevisionId!.Value.ToString("D"), coverage.CalendarRevision);
            var hourlyStart = publishedLeaveDay.WorkingIntervals![0].Start.DateTime;
            var hourlyInput = leaveInput with
            {
                Days = [new(overnight, Leave.Domain.LeaveDayPortion.Hourly, hourlyStart, hourlyStart.AddMinutes(60))],
                Reason = "One hour on the published shift"
            };
            var scheduledStart = publishedLeaveDay.WorkingIntervals[0].Start;
            overtime.Rows.Add(new(Guid.NewGuid(), employee, overnight, scheduledStart.AddMinutes(30), scheduledStart.AddHours(2), "Approved"));
            var overtimeConflict = await Assert.ThrowsAsync<InvalidOperationException>(() => leaveDrafts.PreviewAsync(hourlyInput, default));
            Assert.Contains("overlaps submitted or approved overtime", overtimeConflict.Message);
            overtime.Rows.Clear();
            var hourly = await leaveDrafts.SaveAsync(null, hourlyInput, default);
            var savedHour = Assert.Single((await leaveDrafts.GetAsync(hourly.Application.Id, default)).Days);
            Assert.Equal(60, savedHour.CoveredMinutes);
            Assert.Equal(0.18m, savedHour.Days);
            Assert.Equal(hourlyStart, savedHour.StartsAtLocal);
            var ctoType = await sp.GetRequiredService<LeavePolicyService>().SaveAsync(null,
                new("CTO", "Overtime CTO", null, true, true, false, 0, null, true, true, null, null,
                    new(AllowHourly: true)), default);
            await sp.GetRequiredService<LeaveBalanceService>().SavePeriodAsync(null,
                new(ctoType.Id, "CTO period", overnight, overnight.AddDays(5), null), default);
            await sp.GetRequiredService<ILeaveOvertimeCredits>().CreditAsync(new(Company.DefaultId, employee,
                ctoType.Id, Guid.NewGuid(), Guid.NewGuid(), 1m, overnight, overnight.AddDays(4), "Verified overtime"), default);
            var ctoInput = hourlyInput with { CtoOnly = true, LeaveTypeId = ctoType.Id };
            var ctoPreview = await leaveDrafts.PreviewAsync(ctoInput, default);
            Assert.Equal(1m, ctoPreview.AvailableDays);
            var ctoDraft = await leaveDrafts.SaveAsync(null, ctoInput, default);
            Assert.True(ctoDraft.CtoOnly);
            await Assert.ThrowsAsync<ArgumentException>(() => leaveDrafts.SaveAsync(ctoDraft.Application.Id,
                ctoInput with { CtoOnly = false, RowVersion = ctoDraft.RowVersion }, default));

            var replace = new ScheduleChangeInput(employee, overnight, publishedLeaveDay.RevisionId!.Value,
                longShift.RevisionId, false, "Update overnight staffing", null);
            var replacement = await changes.SaveAsync(null, replace, true, default);
            var leaveSubmit = sp.GetRequiredService<LeaveSubmissionService>();
            var recalculate = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                leaveSubmit.SubmitAsync(leaveDraft.Application.Id, leaveDraft.RowVersion, default));
            Assert.Contains("Recalculate", recalculate.Message);
            var refreshed = await leaveDrafts.SaveAsync(leaveDraft.Application.Id, leaveInput with { RowVersion = leaveDraft.RowVersion }, default);
            var leaveWorkflow = await workflowService.SaveAsync(null, new("LEAVE", "LEAVE", "Review leave", ApprovalMode.Sequential, 1,
                ApprovalCoverageMode.AllEmployees, anchor.AddDays(-30), null,
                [new(1, "Supervisor", ApprovalCompletionRule.AnyOne, [employee], true)], [], null), default);
            await workflowService.SetStatusAsync(leaveWorkflow.Workflow.Id, new(true, leaveWorkflow.RowVersion), default);
            var pendingLeave = await leaveSubmit.SubmitAsync(refreshed.Application.Id, refreshed.RowVersion, default);
            Assert.Equal("Pending", pendingLeave.Application.Status);
            await Assert.ThrowsAsync<ScheduleChangeConflictException>(() => changes.SaveAsync(null, replace with
                { OriginalRevisionId = replacement.AppliedRevisionId!.Value, ShiftRevisionId = null, IsRest = true }, true, default));
            await configurationService.SaveHolidayAsync(Company.DefaultId, null, overnight, "Holiday added later", null, default);
            var afterHoliday = await leaveDrafts.GetAsync(refreshed.Application.Id, default);
            Assert.Equal(0.5m, afterHoliday.Application.TotalDays);
            Assert.Equal(refreshed.Days[0].CoveredIntervals, afterHoliday.Days[0].CoveredIntervals);

            var raceDate = overnight.AddDays(3);
            await schedules.SaveAsync(null, new([employee], revised.RevisionId, raceDate, raceDate, raceDate, null), default);
            var raceDay = Assert.Single((await schedules.PublishAsync(new([employee], raceDate, raceDate), false, default)).Days);
            var raceLeave = await leaveDrafts.SaveAsync(null, leaveInput with
                { StartDate = raceDate, EndDate = raceDate, Days = null }, default);
            var raceChange = replace with { WorkDate = raceDate, OriginalRevisionId = raceDay.RevisionId!.Value };
            async Task<bool> RaceLeaveAndScheduleAsync(bool submitLeave)
            {
                await using var action = provider.CreateAsyncScope();
                try
                {
                    if (submitLeave) await action.ServiceProvider.GetRequiredService<LeaveSubmissionService>()
                        .SubmitAsync(raceLeave.Application.Id, raceLeave.RowVersion, default);
                    else await action.ServiceProvider.GetRequiredService<ScheduleChangeService>().SaveAsync(null, raceChange, true, default);
                    return true;
                }
                catch (InvalidOperationException error) when (error.Message.Contains("pending or approved leave", StringComparison.OrdinalIgnoreCase)
                    || error.Message.Contains("Recalculate", StringComparison.OrdinalIgnoreCase)) { return false; }
            }
            Assert.Single(await Task.WhenAll(RaceLeaveAndScheduleAsync(true), RaceLeaveAndScheduleAsync(false)), success => success);

            var rangeStart = anchor.AddDays(60);
            var rangeEnd = rangeStart.AddDays(1);
            await schedules.SaveAsync(null, new([employee], revised.RevisionId, rangeStart, rangeStart, rangeEnd, null), default);
            var range = (await schedules.PublishAsync(new([employee], rangeStart, rangeEnd), false, default)).Days;
            var batchInput = new ScheduleChangeInput(employee, rangeStart, range[0].RevisionId!.Value, null, true, "Rotate coverage", null,
                Lines: [new(rangeStart, range[0].RevisionId!.Value, null, "Rest"), new(rangeEnd, range[1].RevisionId!.Value, latest.RevisionId, "Cover")]);
            Assert.Equal(2, (await changes.PreviewAsync(batchInput, false, default)).Lines!.Length);
            var batch = await changes.SaveAsync(null, batchInput, false, default);
            var duplicateBatch = await changes.SaveAsync(null, batchInput, false, default);
            var batchPending = await changes.SubmitAsync(batch.Id, new(batch.RowVersion), default);
            await Assert.ThrowsAsync<ScheduleChangeConflictException>(() => changes.SubmitAsync(duplicateBatch.Id, new(duplicateBatch.RowVersion), default));
            var batchRequest = await approvals.Requests.AsNoTracking().Include(row => row.Levels).ThenInclude(level => level.Tasks)
                .SingleAsync(row => row.Id == batchPending.ApprovalRequestId);
            await decision.DecideAsync(batchRequest.Id, batchRequest.Levels[0].Tasks[0].Id, ApprovalDecision.Approve, null, default);
            await sp.GetRequiredService<ApprovalOutcomeDispatcher>().DispatchAsync(default);
            var batchDays = await calendar.ReadPublishedAsync(Company.DefaultId, employee, rangeStart, rangeEnd, default);
            Assert.Equal(ScheduleDayStatus.Rest, batchDays[0].Status);
            Assert.Equal(latest.RevisionId, batchDays[1].ShiftRevisionId);
            Assert.All(batchDays, item => Assert.Equal(2, item.Revision));

            sp.GetRequiredService<TestScope>().Selected = second.Id;
            Assert.Empty(await service.ListAsync(default));
            Assert.Empty(await patterns.ListAsync(default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => changes.DetailsAsync(draft.Id, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => calendar.ReadAsync(second.Id, employee, anchor, anchor.AddDays(1), default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => calendar.ReadAsync(Company.DefaultId, employee, anchor, anchor, default));
            await Assert.ThrowsAsync<ArgumentException>(() => patterns.SaveAsync(null, inputPattern, default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveAsync(created.Id, input with { RowVersion = updated.RowVersion }, default));
            Assert.Equal(1, (await service.SaveAsync(null, input, default)).Version);
        }
        finally { await database.Database.EnsureDeletedAsync(); }
    }

    private sealed class TestOvertimeCheck : IScheduleOvertimeCheck
    {
        public List<ScheduleOvertimeConflict> Rows { get; } = [];
        public Task<ScheduleOvertimeConflict[]> OpenAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to,
            CancellationToken ct) => Task.FromResult(Rows.Where(row =>
                employees.Contains(row.EmployeeId) && row.WorkDate >= from && row.WorkDate <= to).ToArray());
    }

    private sealed class TestScope : ISchedulingAccess, ICompanyContext, IApprovalAccess, IApprovalExecutionAccess,
        IScheduleChangeBackgroundCompany, ILeaveAccess, ILeaveRecoveryCompany
    {
        public Guid Selected { get; set; } = Company.DefaultId;
        public Guid? CompanyId => Selected;
        public bool CanReadCompany(Guid id) => id == Selected;
        public bool CanWriteCompany(Guid id) => id == Selected;
        public SchedulingActor Require(string permission, bool write) => new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId, true, true);
        public ApprovalActor RequireCompany(bool management) => new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId, Guid.NewGuid());
        ApprovalExecutionActor IApprovalExecutionAccess.RequireCompany(bool write) => new(RequireCompany(write), true, true, true);
        public IDisposable Enter(Guid companyId) => new EmptyScope();
        public LeaveActor RequireCompany(string permission, bool write) => new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId);
        public void Select(Guid companyId) => Selected = companyId;
        private sealed class EmptyScope : IDisposable { public void Dispose() { } }
    }

    private sealed class SchedulingClock : TimeProvider
    {
        private DateTimeOffset now = new(2027, 1, 1, 6, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan amount) => now += amount;
    }

    private sealed class LostScheduleReceipt { public bool Interrupt { get; set; } }

    private sealed class InterruptScheduleReceipt(ApprovalConsumerService service, LostScheduleReceipt loss) : IApprovalConsumerService
    {
        public async Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission input, CancellationToken ct)
        {
            var receipt = await service.SubmitAsync(input, ct);
            if (!loss.Interrupt) return receipt;
            loss.Interrupt = false;
            throw new TimeoutException("The receipt was lost after commit.");
        }

        public Task<ApprovalConsumerStatus?> GetStatusAsync(ApprovalSourceCycle cycle, CancellationToken ct) => service.GetStatusAsync(cycle, ct);
        public Task<ApprovalConsumerStatus> CancelAsync(ApprovalSourceCycle cycle, CancellationToken ct) => service.CancelAsync(cycle, ct);
    }
}
