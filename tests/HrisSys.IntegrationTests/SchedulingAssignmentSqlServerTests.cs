using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure;
using Approvals.Infrastructure.Persistence;
using Leave.Application;
using Leave.Infrastructure;
using Leave.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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

public sealed class SchedulingAssignmentSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task RangeTemplatePreviewsConflictsReplacementAndIdempotency()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_SchedulingAssignmentTest_"
            + Guid.NewGuid().ToString("N");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOrganizationInfrastructure(config);
        services.AddSchedulingInfrastructure(config);
        services.AddLeaveInfrastructure(config);
        services.AddApprovalsInfrastructure(config);
        services.AddScheduleChangeIntegration<TestScope>();
        services.AddLeaveApprovalIntegration<TestScope>();
        var clock = new SchedulingClock();
        services.AddSingleton<TimeProvider>(clock);
        var leave = new FakeLeaveCheck();
        var overtime = new FakeOvertimeCheck();
        services.AddSingleton<IScheduleChangeLeaveCheck>(leave);
        services.AddSingleton<IScheduleOvertimeCheck>(overtime);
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
            await using (var leaveDb = new LeaveDbContext(new DbContextOptionsBuilder<LeaveDbContext>().UseSqlServer(connection).Options))
            {
                await leaveDb.Database.MigrateAsync();
            }
            await sp.GetRequiredService<ApprovalsDbContext>().Database.MigrateAsync();
            await database.Database.MigrateAsync();

            var companyId = Company.DefaultId;
            var employee = OrganizationSeeder.DefaultEmployeeId;
            var shifts = sp.GetRequiredService<ShiftService>();
            var patterns = sp.GetRequiredService<PatternService>();
            var schedules = sp.GetRequiredService<EmployeeScheduleService>();
            var calendar = sp.GetRequiredService<IEmployeeScheduleCalendar>();

            var dayShift = await shifts.SaveAsync(null, new ShiftInput("DAY", "Day shift", new(9, 0), new(17, 0), 0, true, [], null), default);
            var nightShift = await shifts.SaveAsync(null, new ShiftInput("NIGHT", "Night shift", new(22, 0), new(6, 0), 1, true, [], null), default);
            var longShift = await shifts.SaveAsync(null, new ShiftInput("LONG", "Long shift", new(23, 30), new(23, 0), 1, true, [], null), default);

            var options = await schedules.OptionsAsync(default);
            Assert.Equal(new DateOnly(2027, 1, 1), options.LocalToday);
            Assert.Contains(options.Shifts!, shift => shift.RevisionId == dayShift.RevisionId);
            Assert.Contains(options.Employees, choice => choice.Id == employee && choice.Number == "ADMIN-001");

            var search = await schedules.PreviewTargetsAsync(new(null, null, "ADMIN-001"), default);
            Assert.Equal(employee, Assert.Single(search).Id);
            Assert.Empty(await schedules.PreviewTargetsAsync(new(null, null, "no-match"), default));
            Assert.Contains(await schedules.PreviewTargetsAsync(new(null, null, null), default), choice => choice.Id == employee);
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewTargetsAsync(new([employee], null, "admin"), default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                schedules.PreviewTargetsAsync(new(null, Guid.NewGuid(), null), default));

            var effectiveFrom = new DateOnly(2027, 1, 4);
            var effectiveTo = new DateOnly(2027, 1, 10);
            var rangeInput = new ScheduleAssignmentInput([employee], Guid.Empty, default, effectiveFrom, effectiveTo, null,
                Name: "Weekday coverage", AssignmentType: ScheduleAssignmentType.Range, ShiftRevisionId: dayShift.RevisionId,
                WorkingDays: [1, 2, 3, 4, 5], Remarks: "  weekday note  ");
            var rangePreview = await schedules.PreviewAssignmentAsync(rangeInput, default);
            Assert.Equal(7, rangePreview.DurationDays);
            Assert.Equal(5, rangePreview.WorkingDays);
            Assert.Equal(2, rangePreview.RestDays);
            Assert.Equal(5 * dayShift.ExpectedMinutes, rangePreview.TotalExpectedMinutes);
            Assert.Equal(7, rangePreview.Days.Length);
            Assert.All(rangePreview.Days.Take(5), day =>
            {
                Assert.False(day.IsRest);
                Assert.Equal(dayShift.RevisionId, day.ShiftRevisionId);
                Assert.Equal(dayShift.ExpectedMinutes, day.ExpectedMinutes);
                Assert.NotNull(day.StartsAt);
                Assert.NotNull(day.EndsAt);
            });
            Assert.All(rangePreview.Days.Skip(5), day => Assert.True(day.IsRest));
            Assert.Empty(rangePreview.Conflicts);
            Assert.True(rangePreview.CanSave);
            Assert.False(rangePreview.RequiresReplacement);
            Assert.False(rangePreview.RequiresAcknowledgement);

            var allDaysPreview = await schedules.PreviewAssignmentAsync(rangeInput with { WorkingDays = null }, default);
            Assert.Equal(7, allDaysPreview.WorkingDays);
            Assert.Equal(0, allDaysPreview.RestDays);
            Assert.Equal(7 * dayShift.ExpectedMinutes, allDaysPreview.TotalExpectedMinutes);
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewAssignmentAsync(rangeInput with { WorkingDays = [] }, default));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewAssignmentAsync(rangeInput with { WorkingDays = [0] }, default));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewAssignmentAsync(rangeInput with { ShiftRevisionId = null }, default));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewAssignmentAsync(rangeInput with { TemplateRevisionId = Guid.NewGuid() }, default));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewAssignmentAsync(rangeInput with { EffectiveTo = effectiveFrom.AddDays(-1) }, default));

            var operation = Guid.NewGuid();
            var saved = Assert.Single(await schedules.SaveAsync(null, rangeInput with { OperationId = operation }, default));
            Assert.Equal("Weekday coverage", saved.Name);
            Assert.Equal(ScheduleAssignmentType.Range, saved.AssignmentType);
            Assert.Equal(dayShift.RevisionId, saved.ShiftRevisionId);
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, saved.WorkingDays!);
            Assert.Null(saved.RotationStartPosition);
            Assert.Equal("weekday note", saved.Remarks);
            Assert.Equal(7, saved.DurationDays);
            Assert.NotEqual(default, saved.CreatedAtUtc);
            var generatedPattern = await database.Patterns.Include(pattern => pattern.Days)
                .SingleAsync(pattern => pattern.Id == saved.PatternVersionId);
            Assert.True(generatedPattern.IsGenerated);
            Assert.False(generatedPattern.IsActive);
            Assert.Equal(7, generatedPattern.CycleLength);
            Assert.Equal(5, generatedPattern.Days.Count(day => day.ShiftRevisionId == dayShift.RevisionId));
            Assert.Equal(2, generatedPattern.Days.Count(day => day.ShiftRevisionId is null));
            var patternCount = await database.Patterns.CountAsync();
            var replayed = Assert.Single(await schedules.SaveAsync(null, rangeInput with { OperationId = operation }, default));
            Assert.Equal(saved.Id, replayed.Id);
            Assert.Equal(patternCount, await database.Patterns.CountAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => schedules.SaveAsync(null,
                rangeInput with { OperationId = operation, Name = "Different" }, default));
            var refreshedOptions = await schedules.OptionsAsync(default);
            Assert.DoesNotContain(refreshedOptions.Patterns, pattern => pattern.RevisionId == saved.PatternVersionId);
            Assert.Contains(refreshedOptions.Shifts!, shift => shift.RevisionId == dayShift.RevisionId);

            var publish = new SchedulePublishInput([employee], effectiveFrom, effectiveTo);
            var firstPublish = await schedules.PublishAsync(publish, false, default);
            Assert.Equal(7, firstPublish.Created);
            Assert.Equal(0, (await schedules.PublishAsync(publish, false, default)).Created);
            var publishedWeek = await calendar.ReadPublishedAsync(companyId, employee, effectiveFrom, effectiveTo, default);
            Assert.Equal(5, publishedWeek.Count(day => day.Status == ScheduleDayStatus.Working));
            Assert.Equal(2, publishedWeek.Count(day => day.Status == ScheduleDayStatus.Rest));

            var replacementInput = rangeInput with
            {
                Name = "Replacement coverage",
                WorkingDays = [1, 2, 3, 4, 5, 6, 7],
                ReplaceConflicts = false,
            };
            var conflicts = await schedules.PreviewAssignmentAsync(replacementInput, default);
            Assert.Contains(conflicts.Conflicts, conflict =>
                conflict.Type == ScheduleAssignmentConflictType.OverlappingAssignment && conflict.CanReplace);
            Assert.Equal(7, conflicts.Conflicts.Count(conflict =>
                conflict.Type == ScheduleAssignmentConflictType.PublishedScheduleConflict && conflict.CanReplace));
            Assert.False(conflicts.CanSave);
            Assert.True(conflicts.RequiresReplacement);
            Assert.False(conflicts.RequiresAcknowledgement);
            var acknowledgedPreview = await schedules.PreviewAssignmentAsync(replacementInput with { ReplaceConflicts = true }, default);
            Assert.True(acknowledgedPreview.CanSave);
            var overlapError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                schedules.SaveAsync(null, replacementInput, default));
            Assert.Equal("At least one selected employment already has an overlapping schedule assignment.", overlapError.Message);
            var replacement = Assert.Single(await schedules.SaveAsync(null, replacementInput with { ReplaceConflicts = true }, default));
            Assert.NotEqual(saved.Id, replacement.Id);
            var currentAssignments = await schedules.AssignmentsAsync(employee, default);
            Assert.Equal(replacement.Id, Assert.Single(currentAssignments).Id);

            var replacePublishPreview = await schedules.PublishAsync(
                new([employee], effectiveFrom, effectiveTo, ReplaceConflicts: true), true, default);
            Assert.Empty(replacePublishPreview.Errors);
            Assert.Equal(7, replacePublishPreview.Days.Length);
            var publishOperation = Guid.NewGuid();
            var replacePublish = new SchedulePublishInput([employee], effectiveFrom, effectiveTo, true, publishOperation);
            var replaced = await schedules.PublishAsync(replacePublish, false, default);
            Assert.Equal(7, replaced.Created);
            var rowsAfterReplace = await database.PublishedDays.Where(day => day.CompanyId == companyId &&
                day.EmployeeId == employee && day.WorkDate >= effectiveFrom && day.WorkDate <= effectiveTo).ToArrayAsync();
            Assert.Equal(14, rowsAfterReplace.Length);
            Assert.Equal(7, rowsAfterReplace.Count(day => !day.IsCurrent && day.Revision == 1));
            Assert.Equal(7, rowsAfterReplace.Count(day => day.IsCurrent && day.Revision == 2));
            var publishReplay = await schedules.PublishAsync(replacePublish, false, default);
            Assert.Equal(0, publishReplay.Created);
            Assert.Equal(14, await database.PublishedDays.CountAsync(day => day.CompanyId == companyId &&
                day.EmployeeId == employee && day.WorkDate >= effectiveFrom && day.WorkDate <= effectiveTo));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                schedules.PublishAsync(replacePublish with { ReplaceConflicts = false }, false, default));

            clock.Advance(TimeSpan.FromDays(5));
            var historicalReplacement = await schedules.PublishAsync(
                new([employee], effectiveFrom, effectiveTo, true, Guid.NewGuid()), false, default);
            Assert.Equal(5, historicalReplacement.Created);
            var historicalDays = await database.PublishedDays.Where(day => day.CompanyId == companyId &&
                day.EmployeeId == employee && day.IsCurrent &&
                day.WorkDate >= effectiveFrom && day.WorkDate <= effectiveFrom.AddDays(1)).ToArrayAsync();
            Assert.Equal(2, historicalDays.Length);
            Assert.All(historicalDays, day =>
            {
                Assert.True(day.IsCurrent);
                Assert.Equal(2, day.Revision);
            });
            var futureDays = await database.PublishedDays.Where(day => day.CompanyId == companyId &&
                day.EmployeeId == employee && day.WorkDate > effectiveFrom.AddDays(1) && day.WorkDate <= effectiveTo).ToArrayAsync();
            Assert.Equal(15, futureDays.Length);
            Assert.Equal(5, futureDays.Count(day => day.IsCurrent && day.Revision == 3));
            Assert.Equal(5, futureDays.Count(day => !day.IsCurrent && day.Revision == 2));
            Assert.Equal(5, futureDays.Count(day => !day.IsCurrent && day.Revision == 1));

            var rotationPattern = await patterns.SaveAsync(null, new PatternInput("ROT3", "Three day rotation",
                SchedulePatternKind.Rotating, 3, true,
                [new(1, dayShift.RevisionId, false), new(2, null, true), new(3, null, true)], null), default);
            var templateFrom = new DateOnly(2027, 1, 18);
            var templateInput = new ScheduleAssignmentInput([employee], rotationPattern.RevisionId, default,
                templateFrom, templateFrom.AddDays(2), null, Name: "Rotated coverage",
                AssignmentType: ScheduleAssignmentType.Template, RotationStartPosition: 2);
            var templatePreview = await schedules.PreviewAssignmentAsync(templateInput, default);
            Assert.Equal(1, templatePreview.WorkingDays);
            Assert.Equal(2, templatePreview.RestDays);
            Assert.Equal(dayShift.ExpectedMinutes, templatePreview.TotalExpectedMinutes);
            Assert.True(templatePreview.Days[0].IsRest);
            Assert.True(templatePreview.Days[1].IsRest);
            Assert.False(templatePreview.Days[2].IsRest);
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewAssignmentAsync(templateInput with { RotationStartPosition = 4 }, default));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewAssignmentAsync(templateInput with { ShiftRevisionId = dayShift.RevisionId }, default));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                schedules.PreviewAssignmentAsync(templateInput with { WorkingDays = [1] }, default));
            var templateSaved = Assert.Single(await schedules.SaveAsync(null, templateInput, default));
            Assert.Equal(rotationPattern.RevisionId, templateSaved.PatternVersionId);
            Assert.Equal(2, templateSaved.RotationStartPosition);
            Assert.Equal(templateFrom.AddDays(-1), templateSaved.CycleAnchorDate);
            Assert.Null(templateSaved.ShiftRevisionId);
            Assert.Equal(3, templateSaved.DurationDays);

            var leaveDate = new DateOnly(2027, 1, 25);
            var overtimeDate = leaveDate.AddDays(1);
            leave.Days.Add(new(employee, leaveDate));
            overtime.Rows.Add(new(Guid.NewGuid(), employee, overtimeDate,
                new DateTimeOffset(overtimeDate.ToDateTime(new TimeOnly(18, 0)), TimeSpan.Zero),
                new DateTimeOffset(overtimeDate.ToDateTime(new TimeOnly(20, 0)), TimeSpan.Zero)));
            var conflictInput = new ScheduleAssignmentInput([employee], Guid.Empty, default, leaveDate, overtimeDate, null,
                Name: "Acknowledged range", AssignmentType: ScheduleAssignmentType.Range,
                ShiftRevisionId: dayShift.RevisionId, WorkingDays: [1, 2]);
            var conflictPreview = await schedules.PreviewAssignmentAsync(conflictInput, default);
            Assert.Contains(conflictPreview.Conflicts, conflict =>
                conflict.Type == ScheduleAssignmentConflictType.ApprovedLeave && conflict.CanReplace);
            Assert.Contains(conflictPreview.Conflicts, conflict =>
                conflict.Type == ScheduleAssignmentConflictType.ExistingOvertime && conflict.CanReplace);
            Assert.Equal(2, conflictPreview.Conflicts.Length);
            Assert.True(conflictPreview.RequiresAcknowledgement);
            Assert.False(conflictPreview.CanSave);
            Assert.False(conflictPreview.RequiresReplacement);
            var acknowledged = await schedules.PreviewAssignmentAsync(conflictInput with { ReplaceConflicts = true }, default);
            Assert.True(acknowledged.CanSave);
            Assert.True(acknowledged.RequiresAcknowledgement);
            Assert.Equal(2, acknowledged.Conflicts.Length);
            await Assert.ThrowsAsync<InvalidOperationException>(() => schedules.SaveAsync(null, conflictInput, default));
            var conflictSaved = Assert.Single(await schedules.SaveAsync(null, conflictInput with { ReplaceConflicts = true }, default));
            Assert.Equal("Acknowledged range", conflictSaved.Name);
            Assert.Single(leave.Days);
            Assert.Single(overtime.Rows);

            var overnightFrom = new DateOnly(2027, 2, 1);
            var overnightTo = overnightFrom.AddDays(1);
            var publishedNight = Assert.Single(await schedules.SaveAsync(null, new ScheduleAssignmentInput(
                [employee], Guid.Empty, default, overnightTo, overnightTo, null, Name: "Night coverage",
                AssignmentType: ScheduleAssignmentType.Range, ShiftRevisionId: nightShift.RevisionId,
                WorkingDays: [2]), default));
            Assert.Equal(1, (await schedules.PublishAsync(
                new([employee], overnightTo, overnightTo), false, default)).Created);
            var overnightPreview = await schedules.PreviewAssignmentAsync(new ScheduleAssignmentInput(
                [employee], Guid.Empty, default, overnightFrom, overnightTo, null, Name: "Long coverage",
                AssignmentType: ScheduleAssignmentType.Range, ShiftRevisionId: longShift.RevisionId,
                WorkingDays: [1]), default);
            var overnightConflict = Assert.Single(overnightPreview.Conflicts, conflict =>
                conflict.Type == ScheduleAssignmentConflictType.OvernightConflict);
            Assert.True(overnightConflict.CanReplace);
            Assert.Contains("overlapping shifts", overnightConflict.Message);
            Assert.Contains(overnightPreview.Conflicts, conflict =>
                conflict.Type == ScheduleAssignmentConflictType.PublishedScheduleConflict &&
                conflict.WorkDate == overnightTo && conflict.CanReplace);
            Assert.False(overnightPreview.CanSave);
            Assert.True(overnightPreview.RequiresReplacement);
            Assert.True((await schedules.PreviewAssignmentAsync(new ScheduleAssignmentInput(
                [employee], Guid.Empty, default, overnightFrom, overnightTo, null, Name: "Long coverage",
                AssignmentType: ScheduleAssignmentType.Range, ShiftRevisionId: longShift.RevisionId,
                WorkingDays: [1], ReplaceConflicts: true), default)).CanSave);

            var testScope = sp.GetRequiredService<TestScope>();
            testScope.Selected = second.Id;
            Assert.Empty(await schedules.PreviewTargetsAsync(new(null, null, null), default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => schedules.SaveAsync(null,
                rangeInput with { OperationId = Guid.NewGuid() }, default));
            Assert.Empty(await database.Patterns.Where(pattern => pattern.CompanyId == second.Id).ToArrayAsync());
            testScope.Selected = companyId;
            Assert.NotEqual(Guid.Empty, publishedNight.Id);
            Assert.True(await database.Patterns.CountAsync(pattern => pattern.IsGenerated && pattern.CompanyId == companyId) >= 4);
        }
        finally { await database.Database.EnsureDeletedAsync(); }
    }

    private sealed class TestScope : ISchedulingAccess, ICompanyContext, IApprovalAccess, IApprovalExecutionAccess,
        IScheduleChangeBackgroundCompany, ILeaveAccess, ILeaveRecoveryCompany
    {
        public Guid Selected { get; set; } = Company.DefaultId;
        public Guid? CompanyId => Selected;
        public bool CanReadCompany(Guid id) => id == Selected;
        public bool CanWriteCompany(Guid id) => id == Selected;
        public SchedulingActor Require(string permission, bool write) =>
            new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId, true, true);
        public ApprovalActor RequireCompany(bool management) =>
            new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId, Guid.NewGuid());
        ApprovalExecutionActor IApprovalExecutionAccess.RequireCompany(bool write) => new(RequireCompany(write), true, true, true);
        public IDisposable Enter(Guid companyId) => new EmptyScope();
        public LeaveActor RequireCompany(string permission, bool write) =>
            new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId);
        public void Select(Guid companyId) => Selected = companyId;
        private sealed class EmptyScope : IDisposable { public void Dispose() { } }
    }

    private sealed class SchedulingClock : TimeProvider
    {
        private DateTimeOffset now = new(2027, 1, 1, 6, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan amount) => now += amount;
    }

    private sealed class FakeLeaveCheck : IScheduleChangeLeaveCheck
    {
        public HashSet<(Guid EmployeeId, DateOnly Date)> Days { get; } = [];
        public Task<bool> HasLeaveAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct) =>
            Task.FromResult(Days.Contains((employee, date)));
        public Task<LeaveScheduleConflictDay[]> DaysAsync(Guid company, Guid[] employees, DateOnly from, DateOnly to,
            CancellationToken ct) => Task.FromResult(Days.Where(day => employees.Contains(day.EmployeeId) &&
                day.Date >= from && day.Date <= to).Select(day => new LeaveScheduleConflictDay(day.EmployeeId, day.Date)).ToArray());
    }

    private sealed class FakeOvertimeCheck : IScheduleOvertimeCheck
    {
        public List<ScheduleOvertimeConflict> Rows { get; } = [];
        public Task<ScheduleOvertimeConflict[]> OpenAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to,
            CancellationToken ct) => Task.FromResult(Rows.Where(row => employees.Contains(row.EmployeeId) &&
                row.WorkDate >= from && row.WorkDate <= to).ToArray());
    }
}
