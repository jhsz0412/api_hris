using Overtime.Application;
using Overtime.Domain;

namespace HrisSys.IntegrationTests;

public sealed class OvertimeShiftOverrideTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Employee = Guid.NewGuid();
    private static readonly DateOnly WorkDate = new(2027, 3, 31);

    [Fact]
    public async Task AutoBreakDeductionAppliesOnceWithoutDoubleCountingManualBreak()
    {
        var rules = Rules(allowAfterShift: true, minimumMinutes: 30, maximumDailyMinutes: 480);
        var overrides = new OvertimeShiftOverrides(AutoBreakThresholdMinutes: 120, AutoBreakDeductionMinutes: 30);
        var shorterManual = await EvaluateAsync(rules, overrides, 22, 0, 2, 0, 15);
        Assert.Equal(30, shorterManual.Plan.UnpaidBreakMinutes);
        Assert.Equal(210, shorterManual.Plan.RequestedMinutes);
        Assert.Equal(210, shorterManual.Plan.Segments.Sum(x => x.Minutes));
        Assert.Empty(shorterManual.Issues);
        Assert.Equal(30, shorterManual.Plan.ShiftOvertime!.AutoBreakDeductionMinutes);
        Assert.Equal(30, shorterManual.Plan.PolicyRules!.MinimumMinutes);

        var longerManual = await EvaluateAsync(rules, overrides, 22, 0, 2, 0, 45);
        Assert.Equal(45, longerManual.Plan.UnpaidBreakMinutes);
        Assert.Equal(195, longerManual.Plan.RequestedMinutes);
        Assert.Empty(longerManual.Issues);
    }

    [Fact]
    public async Task AutoBreakDoesNotApplyBelowThreshold()
    {
        var rules = Rules(allowAfterShift: true, minimumMinutes: 30, maximumDailyMinutes: 480);
        var overrides = new OvertimeShiftOverrides(AutoBreakThresholdMinutes: 180, AutoBreakDeductionMinutes: 30);
        var preview = await EvaluateAsync(rules, overrides, 22, 0, 0, 0, 0);

        Assert.Equal(0, preview.Plan.UnpaidBreakMinutes);
        Assert.Equal(120, preview.Plan.RequestedMinutes);
        Assert.Empty(preview.Issues);
    }

    [Fact]
    public async Task ShiftOverridesCanOnlyNarrowCompanyLimitsAndPreserveExplicitZeroSemantics()
    {
        var rules = Rules(allowBeforeShift: false, allowAfterShift: true, minimumMinutes: 60, maximumDailyMinutes: 120);
        var narrowed = new OvertimeShiftOverrides(MaximumApplicationMinutes: 0, MaximumDailyMinutes: 0,
            MinimumApplicationMinutes: 0, MinimumDailyMinutes: 0, AllowBeforeShift: true, AllowAfterShift: true);
        var preShift = await EvaluateAsync(rules, narrowed, 3, 0, 4, 0, 0);
        Assert.Contains(preShift.Issues, issue => issue.Message.Contains("pre-shift overtime"));
        Assert.Contains(preShift.Issues, issue => issue.Message.Contains("application limit"));
        Assert.Contains(preShift.Issues, issue => issue.Message.Contains("daily overtime limit"));

        var afterShift = await EvaluateAsync(rules, narrowed, 22, 0, 23, 0, 0);
        Assert.Contains(afterShift.Issues, issue => issue.Message.Contains("application limit"));
        Assert.Contains(afterShift.Issues, issue => issue.Message.Contains("daily overtime limit"));
        Assert.DoesNotContain(afterShift.Issues, issue => issue.Message.Contains("policy minimum"));
    }

    [Fact]
    public async Task ShiftMinimumsAndMaximumBreaksApplyOnTopOfCompanyRules()
    {
        var rules = Rules(allowAfterShift: true, minimumMinutes: 30, maximumDailyMinutes: 480);
        var minimums = new OvertimeShiftOverrides(MinimumApplicationMinutes: 90, MinimumDailyMinutes: 45);
        var preview = await EvaluateAsync(rules, minimums, 22, 0, 22, 40, 0);
        Assert.Contains(preview.Issues, issue => issue.Message.Contains("policy minimum"));
        Assert.Contains(preview.Issues, issue => issue.Message.Contains("minimum daily overtime"));

        var maxBreak = new OvertimeShiftOverrides(MaximumUnpaidBreakMinutes: 0);
        var breakPreview = await EvaluateAsync(rules, maxBreak, 22, 0, 23, 0, 10);
        Assert.Contains(breakPreview.Issues, issue => issue.Message.Contains("unpaid break exceeds"));

        var autoBreakPreview = await EvaluateAsync(rules,
            new OvertimeShiftOverrides(MaximumUnpaidBreakMinutes: 0, AutoBreakThresholdMinutes: 120,
                AutoBreakDeductionMinutes: 20), 22, 0, 2, 0, 0);
        Assert.Equal(20, autoBreakPreview.Plan.UnpaidBreakMinutes);
        Assert.Contains(autoBreakPreview.Issues, issue => issue.Message.Contains("unpaid break exceeds"));
    }

    [Fact]
    public async Task NullOverridesInheritCompanyPolicyAndShiftCannotEnableCompanyDisabledWindow()
    {
        var configuredRules = Rules(allowBeforeShift: false, allowAfterShift: false, minimumMinutes: 60,
            maximumDailyMinutes: 120);
        var explicitAllow = new OvertimeShiftOverrides(AllowBeforeShift: true, AllowAfterShift: true);
        var post = await EvaluateAsync(configuredRules, explicitAllow, 22, 0, 22, 45, 0);
        Assert.Contains(post.Issues, issue => issue.Message.Contains("post-shift overtime"));
        var pre = await EvaluateAsync(configuredRules, explicitAllow, 3, 0, 4, 0, 0);
        Assert.Contains(pre.Issues, issue => issue.Message.Contains("pre-shift overtime"));

        var inheritedRules = Rules(allowAfterShift: true, minimumMinutes: 30, maximumDailyMinutes: 480);
        var inherited = await EvaluateAsync(inheritedRules, new OvertimeShiftOverrides(), 22, 0, 23, 0, 0);
        Assert.Equal(60, inherited.Plan.RequestedMinutes);
        Assert.Empty(inherited.Issues);
        var companyMinimum = await EvaluateAsync(inheritedRules, new OvertimeShiftOverrides(MinimumApplicationMinutes: 0),
            22, 0, 22, 20, 0);
        Assert.Equal(20, companyMinimum.Plan.RequestedMinutes);
        Assert.Contains(companyMinimum.Issues, issue => issue.Message.Contains("policy minimum"));
    }

    [Fact]
    public async Task FlexibleShiftProfileDrivesEligibilityAndIsSnapshottedInThePlan()
    {
        var rules = Rules(allowBeforeShift: false, allowAfterShift: true, minimumMinutes: 30, maximumDailyMinutes: 480);
        var actor = new OvertimeActor(Company, Guid.NewGuid(), Employee);
        var policy = OvertimePolicyRevision.Publish(Company, Guid.NewGuid(), "Company policy",
            new DateOnly(2027, 1, 1), rules);
        var offset = TimeSpan.FromHours(8);
        var profile = new OvertimeShiftProfile("FLEX", "Flexible", "FlexibleCore", 3, false,
            new DateTimeOffset(WorkDate.ToDateTime(new TimeOnly(8, 0)), offset),
            new DateTimeOffset(WorkDate.ToDateTime(new TimeOnly(10, 0)), offset),
            new DateTimeOffset(WorkDate.ToDateTime(new TimeOnly(19, 0)), offset),
            new DateTimeOffset(WorkDate.ToDateTime(new TimeOnly(10, 0)), offset),
            new DateTimeOffset(WorkDate.ToDateTime(new TimeOnly(15, 0)), offset),
            450, "Fixed", true, 10, true, 15, 30);
        var validator = new OvertimeFilingValidator(new OverrideStore(policy), new ProfileDirectory(profile),
            new FixedClock(new DateTimeOffset(2027, 3, 30, 0, 0, 0, TimeSpan.Zero)));

        async Task<OvertimePreview> EvaluateAsync(TimeOnly start, TimeOnly end)
        {
            var draft = new OvertimeDraft(Employee, WorkDate, WorkDate.ToDateTime(start), WorkDate.ToDateTime(end),
                0, false, null, null, []);
            return await validator.EvaluateAsync(actor, null, draft, default);
        }

        var after = await EvaluateAsync(new(20, 0), new(22, 0));
        Assert.Empty(after.Issues);
        Assert.Equal(profile, after.Plan.ShiftProfile);

        var overlapping = await EvaluateAsync(new(18, 30), new(20, 30));
        Assert.Contains(overlapping.Issues, issue => issue.Message.Contains("overlaps a published regular shift"));

        var before = await EvaluateAsync(new(6, 0), new(7, 30));
        Assert.Contains(before.Issues, issue => issue.Message.Contains("pre-shift overtime"));
    }

    private static OvertimeRules Rules(bool allowBeforeShift = false, bool allowAfterShift = true,
        int? minimumMinutes = 30, int? maximumDailyMinutes = 480) => new()
    {
        AllowBeforeShift = allowBeforeShift,
        AllowAfterShift = allowAfterShift,
        AllowRestDays = false,
        AllowHolidays = false,
        MinimumMinutes = minimumMinutes,
        MaximumDailyMinutes = maximumDailyMinutes,
        MinimumUnpaidBreakMinutes = 0,
        Rounding = OvertimeRounding.None,
        RoundingIncrementMinutes = 1,
        RequiresReason = false,
        RequiresAttachment = false
    };

    private static async Task<OvertimePreview> EvaluateAsync(OvertimeRules rules, OvertimeShiftOverrides overrides,
        int startHour, int startMinute, int endHour, int endMinute, int breakMinutes)
    {
        var actor = new OvertimeActor(Company, Guid.NewGuid(), Employee);
        var policy = OvertimePolicyRevision.Publish(Company, Guid.NewGuid(), "Company policy",
            new DateOnly(2027, 1, 1), rules);
        var directory = new OverrideDirectory(overrides);
        var validator = new OvertimeFilingValidator(new OverrideStore(policy), directory,
            new FixedClock(new DateTimeOffset(2027, 3, 30, 0, 0, 0, TimeSpan.Zero)));
        var start = WorkDate.ToDateTime(new TimeOnly(startHour, startMinute));
        var end = WorkDate.AddDays(endHour < startHour || endHour == startHour && endMinute <= startMinute ? 1 : 0)
            .ToDateTime(new TimeOnly(endHour, endMinute));
        var draft = new OvertimeDraft(Employee, WorkDate, start, end, breakMinutes, false, null, null, []);
        return await validator.EvaluateAsync(actor, null, draft, default);
    }

    private sealed class OverrideStore(OvertimePolicyRevision policy) : IOvertimeStore
    {
        public Task<OvertimePolicyRevision?> PolicyAtAsync(Guid company, DateOnly date, CancellationToken ct) =>
            Task.FromResult<OvertimePolicyRevision?>(policy);
        public Task<OvertimeRequest[]> ConflictsAsync(Guid company, Guid employee, Guid? ignore, DateOnly from,
            DateOnly to, CancellationToken ct) => Task.FromResult(Array.Empty<OvertimeRequest>());
        public Task<OvertimeReportRecords> ReportRecordsAsync(Guid company, Guid[] employees, DateOnly? from,
            DateOnly? to, CancellationToken ct) => throw new NotSupportedException();
        public Task<OvertimeCompensationRevision[]> CompensationForVerificationsAsync(Guid company,
            Guid[] verifications, CancellationToken ct) => throw new NotSupportedException();
        public Task<OvertimeCompensationRevision[]> CompensationHistoryAsync(Guid company, Guid verification,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<OvertimeCompensationRevision[]> PendingPayrollAsync(Guid company, Guid[] employees, int offset,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<OvertimePolicyRevision[]> PoliciesAsync(Guid company, CancellationToken ct) => throw new NotSupportedException();
        public Task<T> WriteAsync<T>(Guid company, Func<Task<T>> action, CancellationToken ct) => action();
        public Task<OvertimeRequest?> RequestAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<OvertimeRequest[]> RequestsAsync(Guid company, Guid[] visible, DateOnly? from, DateOnly? to,
            OvertimeRequestState? state, int offset, CancellationToken ct) => throw new NotSupportedException();
        public Task<OvertimeRequestEvent[]> EventsAsync(Guid company, Guid request, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<OvertimeVerificationRevision[]> VerificationHistoryAsync(Guid company, Guid id,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<OvertimeVerificationRevision[]> LatestVerificationsAsync(Guid company, Guid[] employees,
            DateOnly? from, DateOnly? to, int take, CancellationToken ct, OvertimeVerificationOutcome? outcome = null,
            OvertimeCompensationStatus? disposition = null) => throw new NotSupportedException();
        public Task<OvertimeRequest[]> AwaitingVerificationAsync(Guid company, Guid[] employees, DateOnly? from,
            DateOnly? to, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasVerifiedOverlapAsync(Guid company, Guid employee, Guid ignore, OvertimeWindow window,
            CancellationToken ct) => throw new NotSupportedException();
        public void Add(OvertimeCompensationRevision revision) => throw new NotSupportedException();
        public void Add(OvertimePolicyRevision revision) => throw new NotSupportedException();
        public void Add(OvertimeRequest request) => throw new NotSupportedException();
        public void Add(OvertimeRequestEvent entry) => throw new NotSupportedException();
        public void Add(OvertimeVerificationRevision revision) => throw new NotSupportedException();
    }

    private sealed class OverrideDirectory(OvertimeShiftOverrides overrides) : IOvertimeRequestDirectory
    {
        public Task<OvertimeEmployeeChoice[]> VisibleAsync(OvertimeActor actor, string permission, CancellationToken ct) =>
            Task.FromResult<OvertimeEmployeeChoice[]>([new(Employee, "E-01", "Employee")]);
        public Task<OvertimeEmployment> EmploymentAsync(Guid company, Guid id, DateOnly date, CancellationToken ct) =>
            Task.FromResult(new OvertimeEmployment(id, "E-01", "Employee", Guid.Empty, Guid.Empty, Guid.Empty,
                Guid.Empty, true, id));
        public Task<string> TimeZoneAsync(Guid company, CancellationToken ct) => Task.FromResult("Asia/Manila");
        public Task<Dictionary<Guid, string>> DepartmentNamesAsync(Guid company, Guid[] ids, CancellationToken ct) =>
            Task.FromResult(new Dictionary<Guid, string>());
        public Task<OvertimeScheduleDay[]> ScheduleAsync(Guid company, Guid id, DateOnly from, DateOnly to,
            CancellationToken ct)
        {
            var offset = TimeSpan.FromHours(8);
            return Task.FromResult(Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays)
                .Select(date => new OvertimeScheduleDay(date, true, OvertimeWorkClass.WorkingDay, Guid.NewGuid(), "1",
                    "Afternoon shift", new DateTimeOffset(date.ToDateTime(new TimeOnly(14, 0)), offset),
                    new DateTimeOffset(date.ToDateTime(new TimeOnly(22, 0)), offset), null, [], overrides)).ToArray());
        }
        public Task<bool> LeaveConflictAsync(Guid company, Guid id, DateOnly date, OvertimeWindow window,
            TimeZoneInfo zone, CancellationToken ct) => Task.FromResult(false);
        public Task<OvertimeEvidenceChoice[]> EvidenceAsync(OvertimeActor actor, Guid id, CancellationToken ct) =>
            Task.FromResult(Array.Empty<OvertimeEvidenceChoice>());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ProfileDirectory(OvertimeShiftProfile profile) : IOvertimeRequestDirectory
    {
        public Task<OvertimeEmployeeChoice[]> VisibleAsync(OvertimeActor actor, string permission, CancellationToken ct) =>
            Task.FromResult<OvertimeEmployeeChoice[]>([new(Employee, "E-01", "Employee")]);
        public Task<OvertimeEmployment> EmploymentAsync(Guid company, Guid id, DateOnly date, CancellationToken ct) =>
            Task.FromResult(new OvertimeEmployment(id, "E-01", "Employee", Guid.Empty, Guid.Empty, Guid.Empty,
                Guid.Empty, true, id));
        public Task<string> TimeZoneAsync(Guid company, CancellationToken ct) => Task.FromResult("Asia/Manila");
        public Task<Dictionary<Guid, string>> DepartmentNamesAsync(Guid company, Guid[] ids, CancellationToken ct) =>
            Task.FromResult(new Dictionary<Guid, string>());
        public Task<OvertimeScheduleDay[]> ScheduleAsync(Guid company, Guid id, DateOnly from, DateOnly to,
            CancellationToken ct)
        {
            var offset = TimeSpan.FromHours(8);
            return Task.FromResult(Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays)
                .Select(date => new OvertimeScheduleDay(date, true, OvertimeWorkClass.WorkingDay, Guid.NewGuid(), "1",
                    "Flexible day", new DateTimeOffset(date.ToDateTime(new TimeOnly(9, 0)), offset),
                    new DateTimeOffset(date.ToDateTime(new TimeOnly(17, 0)), offset), null, [], null,
                    profile with
                    {
                        FlexibleEarliestTimeIn = new DateTimeOffset(date.ToDateTime(new TimeOnly(8, 0)), offset),
                        FlexibleLatestTimeIn = new DateTimeOffset(date.ToDateTime(new TimeOnly(10, 0)), offset),
                        FlexibleLatestTimeOut = new DateTimeOffset(date.ToDateTime(new TimeOnly(19, 0)), offset),
                        CoreStart = new DateTimeOffset(date.ToDateTime(new TimeOnly(10, 0)), offset),
                        CoreEnd = new DateTimeOffset(date.ToDateTime(new TimeOnly(15, 0)), offset)
                    })).ToArray());
        }
        public Task<bool> LeaveConflictAsync(Guid company, Guid id, DateOnly date, OvertimeWindow window,
            TimeZoneInfo zone, CancellationToken ct) => Task.FromResult(false);
        public Task<OvertimeEvidenceChoice[]> EvidenceAsync(OvertimeActor actor, Guid id, CancellationToken ct) =>
            Task.FromResult(Array.Empty<OvertimeEvidenceChoice>());
    }
}
