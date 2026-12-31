using Approvals.Application;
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

public sealed class SchedulingPhase6SqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task PublicationMetadataAndReconciliationPreserveLeaveOvertimeAndHistory()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_SchedulingPhase6_"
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
        services.AddSingleton<TimeProvider>(new FixedClock(new(2027, 1, 1, 6, 0, 0, TimeSpan.Zero)));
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
        var approvals = sp.GetRequiredService<ApprovalsDbContext>();
        try
        {
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            await using (var leaveDb = new LeaveDbContext(new DbContextOptionsBuilder<LeaveDbContext>().UseSqlServer(connection).Options))
                await leaveDb.Database.MigrateAsync();
            await approvals.Database.MigrateAsync();
            await database.Database.MigrateAsync();

            var company = Company.DefaultId;
            var employee = OrganizationSeeder.DefaultEmployeeId;
            var shifts = sp.GetRequiredService<ShiftService>();
            var patterns = sp.GetRequiredService<PatternService>();
            var schedules = sp.GetRequiredService<EmployeeScheduleService>();
            var calendar = sp.GetRequiredService<IEmployeeScheduleCalendar>();
            var changes = sp.GetRequiredService<ScheduleChangeService>();

            var flexible = await shifts.SaveAsync(null, new ShiftInput("FLEX", "Flexible day", new(9, 0), new(17, 0), 0, true,
                [new(120, 180, false)], null, "Flexible day shift", ShiftType.Flexible, null, SchedulingMode.FlexibleCore,
                new GracePeriodInput(true, 10, true, 15, 30),
                new FlexibleSettingsInput(420, new(8, 0), new(10, 0), new(18, 0), FlexibleBreakRule.Fixed, new(10, 0), new(15, 0)),
                new ShiftOvertimeInput(AllowBeforeShift: false, AllowAfterShift: true),
                [new ShiftNightDifferentialInput(NightDifferentialKind.Late, true, 0, new(17, 0), 0, new(19, 0))]), default);
            var night = await shifts.SaveAsync(null, new ShiftInput("NIGHT", "Night operation", new(22, 0), new(6, 0), 1, true,
                [new(120, 150, false)], null, "Overnight shift", ShiftType.Night, null, SchedulingMode.Fixed,
                new GracePeriodInput(true, 15, false, 10, 20), null, null,
                [new ShiftNightDifferentialInput(NightDifferentialKind.Early, true, 0, new(22, 0), 1, new(6, 0))]), default);
            Assert.Equal(450, night.ExpectedMinutes);

            var start = new DateOnly(2027, 1, 4);
            var location = Assert.Single(await patterns.LocationsAsync(default));
            var rotationInput = new PatternInput("FLEXROT", "Flexible rotation",
                SchedulePatternKind.Rotating, 2, true,
                [new(1, flexible.RevisionId, false, WorkLocationId: location.Id), new(2, null, true)], null);
            var rotation = await patterns.SaveAsync(null, rotationInput, default);
            var firstLine = (await patterns.GetAsync(rotation.Id, default)).Days[0];
            Assert.Equal(location.Id, firstLine.WorkLocationId);
            Assert.Equal(location.Name, firstLine.Location);
            await Assert.ThrowsAsync<ArgumentException>(() => patterns.SaveAsync(null, rotationInput with
            {
                Days = [rotationInput.Days[0] with { WorkLocationId = Guid.NewGuid() }, rotationInput.Days[1]]
            }, default));
            var early = await shifts.SaveAsync(null, new ShiftInput("EARLY", "Early morning", new(5, 0), new(13, 0),
                0, true, [], null), default);
            var overlap = await Assert.ThrowsAsync<ArgumentException>(() => patterns.SaveAsync(null, rotationInput with
            {
                Days = [new(1, early.RevisionId, false), new(2, night.RevisionId, false)]
            }, default));
            Assert.Contains("cycle days 2 and 1", overlap.Message);
            await schedules.SaveAsync(null, new ScheduleAssignmentInput([employee], rotation.RevisionId, start,
                start, start.AddDays(3), null, Name: "Flexible coverage"), default);

            var leaveApplicationId = Guid.NewGuid();
            leave.Days.Add(new(employee, start, leaveApplicationId, "Approved", start, start));
            var overtimeRequestId = Guid.NewGuid();
            var overtimeDate = start.AddDays(2);
            overtime.Rows.Add(new(overtimeRequestId, employee, overtimeDate,
                new DateTimeOffset(overtimeDate.ToDateTime(new TimeOnly(18, 0)), TimeSpan.FromHours(8)),
                new DateTimeOffset(overtimeDate.ToDateTime(new TimeOnly(20, 0)), TimeSpan.FromHours(8)),
                "Submitted", "Month-end close"));

            var publish = new SchedulePublishInput([employee], start, start.AddDays(3));
            var preview = await schedules.PublishAsync(publish, true, default);
            Assert.Empty(preview.Errors);
            Assert.True(preview.RequiresReconciliation);
            Assert.Equal(2, preview.Reconciliation!.Length);
            Assert.Contains(preview.Reconciliation, row => row.RecordType == "Leave" &&
                row.RecordId == leaveApplicationId && row.Status == "Approved" && row.StartDate == start);
            Assert.Contains(preview.Reconciliation, row => row.RecordType == "Overtime" &&
                row.RecordId == overtimeRequestId && row.Status == "Submitted" && row.WorkDate == overtimeDate);
            Assert.Equal(4, preview.Days.Length);
            Assert.All(preview.Days, day => Assert.False(day.IsPublished));

            var previewDay = preview.Days.Single(day => day.WorkDate == start);
            Assert.Equal("FLEX", previewDay.ShiftCode);
            Assert.Equal(ShiftType.Flexible, previewDay.ShiftType);
            Assert.Equal(SchedulingMode.FlexibleCore, previewDay.SchedulingMode);
            Assert.Equal(1, previewDay.ShiftVersion);
            Assert.False(previewDay.IsOvernight);
            Assert.Equal(420, previewDay.ExpectedMinutes);
            Assert.Equal(2, previewDay.WorkingIntervals!.Count);
            Assert.Single(previewDay.Breaks);
            Assert.Equal(420, previewDay.FlexibleWindow!.RequiredNetMinutes);
            Assert.True(previewDay.GracePeriodPreview!.Enabled);
            Assert.Single(previewDay.ResolvedNightDifferentialWindows!);

            var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                schedules.PublishAsync(publish, false, default));
            Assert.Contains("acknowledge reconciliation", blocked.Message);
            Assert.Equal(0, await database.PublishedDays.CountAsync(day => day.CompanyId == company));

            var operationId = Guid.NewGuid();
            var published = await schedules.PublishAsync(publish with { AcknowledgeReconciliation = true, OperationId = operationId }, false, default);
            Assert.Equal(4, published.Created);
            Assert.True(published.RequiresReconciliation);
            Assert.Single(leave.Days);
            Assert.Single(overtime.Rows);
            Assert.Equal(4, await database.PublishedDays.CountAsync(day => day.CompanyId == company && day.IsCurrent));

            var replayed = await schedules.PublishAsync(publish with { AcknowledgeReconciliation = true, OperationId = operationId }, false, default);
            Assert.Equal(0, replayed.Created);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                schedules.PublishAsync(publish with { AcknowledgeReconciliation = false, OperationId = operationId }, false, default));

            var days = await calendar.ReadAsync(company, employee, start, start.AddDays(3), default);
            var working = days[0];
            Assert.Equal("FLEX", working.ShiftCode);
            Assert.Equal(ShiftType.Flexible, working.ShiftType);
            Assert.Equal(SchedulingMode.FlexibleCore, working.SchedulingMode);
            Assert.False(working.IsOvernight);
            Assert.Equal(420, working.ExpectedMinutes);
            Assert.Equal(2, working.WorkingIntervals!.Count);
            Assert.Single(working.Breaks);
            Assert.Equal(420, working.FlexibleWindow!.RequiredNetMinutes);
            Assert.True(working.GracePeriodPreview!.Enabled);
            Assert.Equal(10, working.GracePeriodPreview.Minutes);
            Assert.Single(working.ResolvedNightDifferentialWindows!, window => window.Kind == NightDifferentialKind.Late);
            Assert.Equal(ScheduleDayStatus.Rest, days[1].Status);
            Assert.Null(days[1].ShiftRevisionId);
            Assert.Empty(days[1].WorkingIntervals!);

            await Assert.ThrowsAsync<ScheduleChangeConflictException>(() => changes.PreviewAsync(
                new ScheduleChangeInput(employee, start, working.RevisionId!.Value, night.RevisionId, false, "Coverage", null),
                false, default));

            var overtimeDay = days[2];
            var changePreview = await changes.PreviewAsync(
                new ScheduleChangeInput(employee, overtimeDate, overtimeDay.RevisionId!.Value, night.RevisionId, false,
                    "Coverage", null), false, default);
            Assert.True(changePreview.RequiresReconciliation);
            Assert.Contains(changePreview.Reconciliation!, row => row.RecordType == "Overtime" && row.RecordId == Guid.Empty);
            Assert.Equal("FLEX", changePreview.Original.ShiftCode);
            Assert.False(changePreview.Original.IsOvernight);
            Assert.Equal("NIGHT", changePreview.Proposed.ShiftCode);
            Assert.Equal(ShiftType.Night, changePreview.Proposed.ShiftType);
            Assert.True(changePreview.Proposed.IsOvernight);
            Assert.Equal(450, changePreview.Proposed.ExpectedMinutes);
            Assert.Equal(2, changePreview.Proposed.WorkingIntervals!.Count);
            Assert.Single(changePreview.Proposed.ResolvedNightDifferentialWindows!, window => window.Kind == NightDifferentialKind.Early);

            var overrideInput = new ScheduleChangeInput(employee, overtimeDate, overtimeDay.RevisionId!.Value,
                night.RevisionId, false, "Coverage", null);
            var hrPreview = await changes.PreviewAsync(overrideInput, true, default);
            Assert.Contains(hrPreview.Reconciliation!, row => row.RecordId == overtimeRequestId);
            await Assert.ThrowsAsync<ScheduleChangeConflictException>(() => changes.SaveAsync(null, overrideInput, true, default));
            await changes.SaveAsync(null, overrideInput with { AcknowledgeReconciliation = true }, true, default);
            var history = await schedules.PublicationHistoryAsync(employee, overtimeDate, default);
            Assert.Collection(history,
                current =>
                {
                    Assert.True(current.IsCurrent);
                    Assert.Equal("NIGHT", current.ShiftCode);
                },
                previous =>
                {
                    Assert.False(previous.IsCurrent);
                    Assert.Equal(overtimeDay.RevisionId, previous.RevisionId);
                    Assert.Equal("FLEX", previous.ShiftCode);
                });
            sp.GetRequiredService<TestScope>().Select(Guid.NewGuid());
            Assert.Empty(await schedules.PublicationHistoryAsync(employee, overtimeDate, default));
            sp.GetRequiredService<TestScope>().Select(company);

            var nightDate = new DateOnly(2027, 1, 11);
            await schedules.SaveAsync(null, new ScheduleAssignmentInput([employee], Guid.Empty, default,
                nightDate, nightDate, null, Name: "Night coverage", AssignmentType: ScheduleAssignmentType.Range,
                ShiftRevisionId: night.RevisionId, WorkingDays: [1]), default);
            var nightPublished = await schedules.PublishAsync(new([employee], nightDate, nightDate), false, default);
            Assert.Equal(1, nightPublished.Created);
            var nightDay = Assert.Single(await calendar.ReadAsync(company, employee, nightDate, nightDate, default));
            Assert.Equal("NIGHT", nightDay.ShiftCode);
            Assert.Equal(ShiftType.Night, nightDay.ShiftType);
            Assert.True(nightDay.IsOvernight);
            Assert.Equal(450, nightDay.ExpectedMinutes);
            Assert.Equal(2, nightDay.WorkingIntervals!.Count);
            Assert.Single(nightDay.Breaks);
            Assert.Equal(15, nightDay.GracePeriodPreview!.Minutes);
            Assert.Single(nightDay.ResolvedNightDifferentialWindows!, window => window.Kind == NightDifferentialKind.Early);
            Assert.Single(leave.Days);
            Assert.Single(overtime.Rows);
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
        public SchedulingActor Require(string permission, bool write) => new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId, true, true);
        public ApprovalActor RequireCompany(bool management) => new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId, Guid.NewGuid());
        ApprovalExecutionActor IApprovalExecutionAccess.RequireCompany(bool write) => new(RequireCompany(write), true, true, true);
        public IDisposable Enter(Guid companyId) => new EmptyScope();
        public LeaveActor RequireCompany(string permission, bool write) => new(Selected, Guid.Empty, OrganizationSeeder.DefaultEmployeeId);
        public void Select(Guid companyId) => Selected = companyId;
        private sealed class EmptyScope : IDisposable { public void Dispose() { } }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeLeaveCheck : IScheduleChangeLeaveCheck
    {
        public List<LeaveScheduleConflictDay> Days { get; } = [];
        public Task<bool> HasLeaveAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct) =>
            Task.FromResult(Days.Any(day => day.EmployeeId == employee && day.Date == date));
        public Task<LeaveScheduleConflictDay[]> DaysAsync(Guid company, Guid[] employees, DateOnly from, DateOnly to,
            CancellationToken ct) => Task.FromResult(Days.Where(day => employees.Contains(day.EmployeeId) &&
                day.Date >= from && day.Date <= to).ToArray());
    }

    private sealed class FakeOvertimeCheck : IScheduleOvertimeCheck
    {
        public List<ScheduleOvertimeConflict> Rows { get; } = [];
        public Task<ScheduleOvertimeConflict[]> OpenAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to,
            CancellationToken ct) => Task.FromResult(Rows.Where(row => employees.Contains(row.EmployeeId) &&
                row.WorkDate >= from && row.WorkDate <= to).ToArray());
    }
}
