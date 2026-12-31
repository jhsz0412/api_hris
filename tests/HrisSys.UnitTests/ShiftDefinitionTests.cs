using Scheduling.Domain;
using Leave.Domain;

namespace HrisSys.UnitTests;

public sealed class ShiftDefinitionTests
{
    [Fact]
    public void OvernightShiftUsesStartDateAndExcludesOnlyUnpaidBreaks()
    {
        var shift = Shift(new(22, 0), new(6, 0), 1, [new(60, 75, true), new(180, 210, false)]);
        var date = new DateOnly(2027, 1, 4);
        var result = shift.Resolve(date, TimeZoneInfo.Utc);
        Assert.Equal(450, shift.ExpectedMinutes);
        Assert.Equal(450, result.ExpectedMinutes);
        Assert.Equal(date.AddDays(1), DateOnly.FromDateTime(result.Interval.End.Date));
        Assert.Equal(30, (Assert.Single(result.UnpaidBreaks).End - result.UnpaidBreaks[0].Start).TotalMinutes);
    }

    [Fact]
    public void RejectsDurationsAndInvalidBreakIntervals()
    {
        Assert.Throws<ArgumentException>(() => Shift(new(22, 0), new(6, 0), 0, []));
        Assert.Throws<ArgumentException>(() => Shift(new(6, 0), new(6, 0), 1, []));
        Assert.Throws<ArgumentException>(() => Shift(new(9, 0), new(17, 0), 0, [new(60, 100, true), new(90, 120, false)]));
        Assert.Throws<ArgumentException>(() => Shift(new(9, 0), new(17, 0), 0, [new(470, 481, false)]));
    }

    [Fact]
    public void DoesNotGuessAmbiguousOrNonexistentEndpoints()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var spring = Shift(new(2, 30), new(5, 0), 0, []);
        var fall = Shift(new(1, 30), new(5, 0), 0, []);
        Assert.Throws<ArgumentException>(() => spring.Resolve(new(2027, 3, 14), zone));
        Assert.Throws<ArgumentException>(() => fall.Resolve(new(2027, 11, 7), zone));
        var across = Shift(new(0, 0), new(5, 0), 0, []);
        Assert.Equal(240, across.Resolve(new(2027, 3, 14), zone).ExpectedMinutes);
    }

    [Fact]
    public void LeaveHalvesSplitActualWorkingTimeAcrossAnOffsetChange()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var date = new DateOnly(2027, 3, 13);
        var shift = Shift(new(22, 0), new(6, 0), 1, [new(120, 150, false)]).Resolve(date, zone);
        var unpaid = Assert.Single(shift.UnpaidBreaks);
        var day = new LeaveScheduledDay(date, true, false, false, false, "revision", zone.Id,
            [new(shift.Interval.Start, unpaid.Start), new(unpaid.End, shift.Interval.End)]);
        var calendar = LeaveCalendar.FromSchedule([day], zone.Id, date);
        var first = calendar.Cover(date, LeaveDayPortion.Morning);
        var second = calendar.Cover(date, LeaveDayPortion.Afternoon);
        Assert.Equal(195, first.CoveredIntervals!.Sum(item => (item.End - item.Start).TotalMinutes));
        Assert.Equal(195, second.CoveredIntervals!.Sum(item => (item.End - item.Start).TotalMinutes));
        Assert.Equal(first.CoveredIntervals![^1].End, second.CoveredIntervals![0].Start);
        Assert.Equal(0.5m, second.Days);
        Assert.Equal(date, second.Date);
        Assert.Equal(TimeSpan.FromHours(-4), second.CoveredIntervals![^1].End.Offset);
    }

    private static ShiftDefinition Shift(TimeOnly start, TimeOnly end, int offset, ShiftBreakInput[] breaks) =>
        ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "S", "Shift", start, end, offset, true, breaks);

    [Fact]
    public void PatternsRequireAnExplicitChoiceForEveryCycleDay()
    {
        Assert.Throws<ArgumentException>(() => Pattern(SchedulePatternKind.Weekly, 2, [new(1, null, true), new(2, null, true)]));
        Assert.Throws<ArgumentException>(() => Pattern(SchedulePatternKind.Rotating, 2, [new(1, null, true)]));
        Assert.Throws<ArgumentException>(() => Pattern(SchedulePatternKind.Rotating, 1, [new(1, Guid.NewGuid(), true)]));
        Assert.Throws<ArgumentException>(() => Pattern(SchedulePatternKind.Rotating, 1, [new(1, null, false)]));
        var anchor = new DateOnly(2027, 1, 4);
        var rotating = Pattern(SchedulePatternKind.Rotating, 2, [new(1, null, true), new(2, Guid.NewGuid(), false)]);
        Assert.Equal(2, rotating.CycleDay(anchor.AddDays(-1), anchor));
        Assert.Equal(1, rotating.CycleDay(anchor.AddDays(2), anchor));
    }

    private static SchedulePattern Pattern(SchedulePatternKind kind, int length, PatternDayInput[] days) =>
        SchedulePattern.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "P", "Pattern", kind, length, true, days);

    [Fact]
    public void SplitShiftCalculatesGrossBreakAndNetMinutesWithExplicitSegments()
    {
        var shift = ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "SPLIT", "Split shift",
            new(8, 0), new(17, 0), 0, true, [new(120, 150, false)], "Front desk split", ShiftType.Split,
            [new(0, new(8, 0), 0, new(12, 0)), new(0, new(13, 0), 0, new(17, 0))]);
        Assert.Equal(480, shift.GrossMinutes);
        Assert.Equal(30, shift.BreakMinutes);
        Assert.Equal(30, shift.UnpaidBreakMinutes);
        Assert.Equal(450, shift.ExpectedMinutes);
        var resolved = shift.Resolve(new DateOnly(2027, 1, 4), TimeZoneInfo.Utc);
        Assert.Equal(450, resolved.ExpectedMinutes);
        Assert.Equal(new TimeOnly(8, 0), TimeOnly.FromDateTime(resolved.Interval.Start.DateTime));
        Assert.Equal(new TimeOnly(17, 0), TimeOnly.FromDateTime(resolved.Interval.End.DateTime));
        Assert.Equal(2, resolved.UnpaidBreaks.Count);
        Assert.Contains(resolved.Breaks, item => item.IsSegmentGap && (item.Interval.End - item.Interval.Start).TotalMinutes == 60);
    }

    [Fact]
    public void SplitShiftSupportsOvernightSegmentsAndRejectsInvalidSegments()
    {
        var shift = ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "NSPLIT", "Night split",
            new(22, 0), new(6, 0), 1, true, [], null, ShiftType.Split,
            [new(0, new(22, 0), 1, new(2, 0)), new(1, new(3, 0), 1, new(6, 0))]);
        Assert.Equal(420, shift.ExpectedMinutes);
        var resolved = shift.Resolve(new DateOnly(2027, 1, 4), TimeZoneInfo.Utc);
        Assert.Equal(420, resolved.ExpectedMinutes);
        Assert.Equal(new DateOnly(2027, 1, 5), DateOnly.FromDateTime(resolved.Interval.End.Date));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "BAD", "Bad split",
            new(8, 0), new(17, 0), 0, true, [], null, ShiftType.Split,
            [new(0, new(8, 0), 0, new(12, 0)), new(0, new(11, 0), 0, new(17, 0))]));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "GAP", "Break across gap",
            new(8, 0), new(17, 0), 0, true, [new(230, 250, false)], null, ShiftType.Split,
            [new(0, new(8, 0), 0, new(12, 0)), new(0, new(13, 0), 0, new(17, 0))]));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "NET", "Zero net",
            new(8, 0), new(12, 0), 0, true, [new(0, 240, false)]));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "SEG", "Segments on fixed",
            new(8, 0), new(12, 0), 0, true, [], null, ShiftType.Day, [new(0, new(8, 0), 0, new(12, 0))]));
    }

    [Fact]
    public void FlexibleShiftStoresGraceAndPreviewWindowsWithoutChangingDatedResolutionRules()
    {
        var grace = new GracePeriodInput(true, 10, true, 15, 30);
        var flexible = new FlexibleSettingsInput(480, new(7, 0), new(10, 0), new(19, 0),
            FlexibleBreakRule.Fixed, new(10, 0), new(15, 0));
        var shift = ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "FLEX", "Flexible day",
            new(9, 0), new(17, 0), 0, true, [new(120, 150, false)], "Core hours", ShiftType.Flexible,
            null, SchedulingMode.FlexibleCore, grace, flexible);
        Assert.Equal(480, shift.ExpectedMinutes);
        Assert.Equal(SchedulingMode.FlexibleCore, shift.SchedulingMode);
        var resolved = shift.Resolve(new DateOnly(2027, 1, 4), TimeZoneInfo.Utc);
        Assert.Equal(480, resolved.ExpectedMinutes);
        Assert.NotNull(resolved.Flexible);
        Assert.Equal(new TimeOnly(7, 0), TimeOnly.FromDateTime(resolved.Flexible!.EarliestTimeIn.DateTime));
        Assert.Equal(new TimeOnly(10, 0), TimeOnly.FromDateTime(resolved.Flexible.LatestTimeIn.DateTime));
        Assert.Equal(new TimeOnly(19, 0), TimeOnly.FromDateTime(resolved.Flexible.LatestTimeOut.DateTime));
        Assert.Equal(new TimeOnly(10, 0), TimeOnly.FromDateTime(resolved.Flexible.CoreStart!.Value.DateTime));
        Assert.Equal(FlexibleBreakRule.Fixed, resolved.Flexible.BreakRule);
        Assert.NotNull(resolved.GracePeriod);
        Assert.Equal(resolved.Interval.Start.AddMinutes(-15), resolved.GracePeriod!.CaptureStart);
        Assert.Equal(resolved.Interval.End.AddMinutes(30), resolved.GracePeriod.CaptureEnd);
        Assert.Equal(resolved.Interval.Start.AddMinutes(10), resolved.GracePeriod.GraceUntil);
    }

    [Fact]
    public void FlexibleDurationAllowsOptionalCoreAndFlexibleBreaksWhileFixedModeRejectsFlexibleSettings()
    {
        var settings = new FlexibleSettingsInput(420, new(8, 0), new(11, 0), new(18, 0), FlexibleBreakRule.Flexible);
        var shift = ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "FLEX2", "Flexible duration",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Flexible, null,
            SchedulingMode.FlexibleDuration, null, settings);
        Assert.Null(shift.CoreStart);
        Assert.Equal(420, shift.ExpectedMinutes);
        Assert.Equal(FlexibleBreakRule.Flexible, shift.BreakRule);

        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "BAD", "Fixed with flex",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Day, null,
            SchedulingMode.Fixed, null, settings));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "BAD2", "Flex missing",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Flexible, null,
            SchedulingMode.FlexibleCore, null, null));
    }

    [Fact]
    public void FlexibleWindowResolvesExplicitOvernightOffsetsAndRequiresFeasibleLatestArrival()
    {
        var workDate = new DateOnly(2027, 1, 4);
        var settings = new FlexibleSettingsInput(420, new(21, 0), new(23, 0), new(6, 0),
            FlexibleBreakRule.Flexible, new(23, 0), new(3, 0), LatestTimeOutDayOffset: 1, CoreEndDayOffset: 1);
        ShiftDefinition MakeShift(FlexibleSettingsInput input) => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(),
            1, "FLEXNIGHT", "Flexible night", new(22, 0), new(5, 0), 1, true, [], shiftType: ShiftType.Flexible,
            schedulingMode: SchedulingMode.FlexibleCore, flexible: input);
        var window = MakeShift(settings).Resolve(workDate, TimeZoneInfo.Utc).Flexible!;
        Assert.Equal(new DateTimeOffset(2027, 1, 5, 6, 0, 0, TimeSpan.Zero), window.LatestTimeOut);
        Assert.Equal(new DateTimeOffset(2027, 1, 5, 3, 0, 0, TimeSpan.Zero), window.CoreEnd);
        Assert.Throws<ArgumentException>(() => MakeShift(settings with { LatestTimeOutDayOffset = 0 }));
        Assert.Throws<ArgumentException>(() => MakeShift(settings with { RequiredNetMinutes = 421 }));
    }

    [Fact]
    public void GraceAndFlexibleValidationRejectInvalidWindowsAndOversizedRequirements()
    {
        var flexible = new FlexibleSettingsInput(480, new(7, 0), new(10, 0), new(19, 0),
            FlexibleBreakRule.Fixed, new(10, 0), new(15, 0));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "G", "Grace",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Day, null, SchedulingMode.Fixed,
            new GracePeriodInput(true, 0, false, 0, 0), null));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "G2", "Grace",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Day, null, SchedulingMode.Fixed,
            new GracePeriodInput(true, 10, false, 721, 0), null));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "F1", "Flex",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Flexible, null, SchedulingMode.FlexibleCore, null,
            flexible with { LatestTimeIn = new(7, 0) }));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "F2", "Flex",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Flexible, null, SchedulingMode.FlexibleCore, null,
            flexible with { CoreStart = new(6, 0) }));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "F3", "Flex",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Flexible, null, SchedulingMode.FlexibleCore, null,
            flexible with { LatestTimeIn = new(11, 0) }));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "F4", "Flex",
            new(9, 0), new(17, 0), 0, true, [new(0, 30, false)], null, ShiftType.Flexible, null, SchedulingMode.FlexibleCore, null,
            flexible with { RequiredNetMinutes = 720 }));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "F5", "Flex",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Flexible, null, SchedulingMode.FlexibleCore, null,
            flexible with { CoreEnd = null }));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "F6", "Flex",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Split, null, SchedulingMode.FlexibleDuration, null,
            flexible));
    }

    [Fact]
    public void NightDifferentialWindowsResolveWithoutOverlapOrDoubleCounting()
    {
        var shift = ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "NIGHT", "Night shift",
            new(22, 0), new(6, 0), 1, true, [], null, ShiftType.Night, null, SchedulingMode.Fixed, null, null, null,
            [new(NightDifferentialKind.Early, true, 0, new(22, 0), 1, new(0, 0)),
             new(NightDifferentialKind.Late, true, 1, new(0, 0), 1, new(2, 0))]);
        var resolved = shift.Resolve(new DateOnly(2027, 1, 4), TimeZoneInfo.Utc);
        Assert.Equal(2, resolved.NightDifferentialWindows!.Count);
        Assert.Equal(new TimeOnly(22, 0), TimeOnly.FromDateTime(resolved.NightDifferentialWindows[0].Interval.Start.DateTime));
        Assert.Equal(new TimeOnly(2, 0), TimeOnly.FromDateTime(resolved.NightDifferentialWindows[1].Interval.End.DateTime));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "DUP", "Dup",
            new(22, 0), new(6, 0), 1, true, [], null, ShiftType.Night, null, SchedulingMode.Fixed, null, null, null,
            [new(NightDifferentialKind.Early, true, 0, new(22, 0), 1, new(1, 0)),
             new(NightDifferentialKind.Early, false, 1, new(1, 0), 1, new(2, 0))]));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "OVR", "Overlap",
            new(22, 0), new(6, 0), 1, true, [], null, ShiftType.Night, null, SchedulingMode.Fixed, null, null, null,
            [new(NightDifferentialKind.Early, true, 0, new(22, 0), 1, new(1, 0)),
             new(NightDifferentialKind.Late, true, 1, new(0, 0), 1, new(2, 0))]));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "BAD", "Bad",
            new(22, 0), new(6, 0), 1, true, [], null, ShiftType.Night, null, SchedulingMode.Fixed, null, null, null,
            [new(NightDifferentialKind.Early, true, 3, new(22, 0), 1, new(0, 0))]));
    }

    [Fact]
    public void ShiftOvertimeSettingsValidateNullableRangesAndZeroSemantics()
    {
        var overtime = new ShiftOvertimeInput(0, 0, 0, 0, 0, false, false, 360, 30);
        var shift = ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "OT", "Overtime shift",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Day, null, SchedulingMode.Fixed, null, null, overtime);
        Assert.Equal(0, shift.OvertimeMaximumApplicationMinutes);
        Assert.Equal(0, shift.OvertimeMaximumDailyMinutes);
        Assert.Equal(0, shift.OvertimeMinimumDailyMinutes);
        Assert.False(shift.OvertimeAllowAfterShift);
        var resolved = shift.Resolve(new DateOnly(2027, 1, 4), TimeZoneInfo.Utc);
        Assert.Equal(360, resolved.Overtime!.AutoBreakThresholdMinutes);
        Assert.Equal(30, resolved.Overtime.AutoBreakDeductionMinutes);
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "OT2", "Bad",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Day, null, SchedulingMode.Fixed, null, null,
            new ShiftOvertimeInput(AutoBreakThresholdMinutes: 30, AutoBreakDeductionMinutes: 30)));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "OT3", "Bad",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Day, null, SchedulingMode.Fixed, null, null,
            new ShiftOvertimeInput(AutoBreakThresholdMinutes: 0, AutoBreakDeductionMinutes: 15)));
        Assert.Throws<ArgumentException>(() => ShiftDefinition.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "OT4", "Bad",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Day, null, SchedulingMode.Fixed, null, null,
            new ShiftOvertimeInput(MaximumDailyMinutes: -1)));
    }

    [Fact]
    public void PatternLinesCaptureShiftSnapshotsAndResolveTimeOverrides()
    {
        var company = Guid.NewGuid();
        var shift = ShiftDefinition.Create(company, Guid.NewGuid(), 1, "DAY", "Day shift",
            new(9, 0), new(17, 0), 0, true, [new(120, 150, false)], "Base day", ShiftType.Day, null,
            SchedulingMode.Fixed);
        var pattern = SchedulePattern.Create(company, Guid.NewGuid(), 1, "LINE", "Line pattern",
            SchedulePatternKind.Rotating, 2, true,
            [
                new(1, shift.Id, false, "Front desk", "Lobby", new(10, 0), new(14, 0), 0),
                new(2, null, true, "Rest", "Off-site"),
            ], "Weekend coverage", new Dictionary<Guid, ShiftDefinition> { [shift.Id] = shift });
        Assert.Equal("Weekend coverage", pattern.Description);
        var working = pattern.Days.Single(day => day.DayNumber == 1);
        Assert.Equal("Front desk", working.LineName);
        Assert.Equal("Lobby", working.Location);
        Assert.Equal(new TimeOnly(10, 0), working.StartTimeOverride);
        Assert.Equal(new TimeOnly(14, 0), working.EndTimeOverride);
        Assert.Equal(0, working.EndDayOffsetOverride);
        Assert.Equal("DAY", working.ShiftCodeSnapshot);
        Assert.Equal("Day shift", working.ShiftNameSnapshot);
        Assert.Equal(ShiftType.Day, working.ShiftTypeSnapshot);
        Assert.Equal(SchedulingMode.Fixed, working.SchedulingModeSnapshot);
        var rest = pattern.Days.Single(day => day.DayNumber == 2);
        Assert.Null(rest.StartTimeOverride);
        Assert.Null(rest.EndDayOffsetOverride);
        Assert.Null(rest.ShiftCodeSnapshot);
        Assert.Equal("Rest", rest.LineName);

        var date = new DateOnly(2027, 1, 4);
        var resolved = shift.ResolveWithTimeOverride(date, TimeZoneInfo.Utc, new(10, 0), new(14, 0), 0);
        Assert.Equal(210, resolved.ExpectedMinutes);
        Assert.Equal(new TimeOnly(10, 0), TimeOnly.FromDateTime(resolved.Interval.Start.DateTime));
        Assert.Equal(new TimeOnly(14, 0), TimeOnly.FromDateTime(resolved.Interval.End.DateTime));
        var breakInterval = Assert.Single(resolved.Breaks);
        Assert.Equal(new TimeOnly(12, 0), TimeOnly.FromDateTime(breakInterval.Interval.Start.DateTime));
        Assert.Equal(new TimeOnly(12, 30), TimeOnly.FromDateTime(breakInterval.Interval.End.DateTime));
        var overnight = shift.ResolveWithTimeOverride(date, TimeZoneInfo.Utc, new(22, 0), new(6, 0), 1);
        Assert.Equal(450, overnight.ExpectedMinutes);
        Assert.Equal(date.AddDays(1), DateOnly.FromDateTime(overnight.Interval.End.Date));
        Assert.Equal(450, shift.Resolve(date, TimeZoneInfo.Utc).ExpectedMinutes);
        var defaultOffset = SchedulePattern.Create(company, Guid.NewGuid(), 1, "DEF", "Default offset",
            SchedulePatternKind.Rotating, 1, true, [new(1, shift.Id, false, null, null, new(9, 0), new(17, 0))],
            null, new Dictionary<Guid, ShiftDefinition> { [shift.Id] = shift });
        Assert.Equal(0, defaultOffset.Days[0].EndDayOffsetOverride);
    }

    [Fact]
    public void PatternLineTimeOverridesRejectUnsupportedShiftsAndInvalidRanges()
    {
        var company = Guid.NewGuid();
        var fixedShift = ShiftDefinition.Create(company, Guid.NewGuid(), 1, "DAY", "Day shift",
            new(9, 0), new(17, 0), 0, true, [new(120, 150, false)], null, ShiftType.Day, null, SchedulingMode.Fixed);
        var splitShift = ShiftDefinition.Create(company, Guid.NewGuid(), 1, "SPLIT", "Split shift",
            new(8, 0), new(17, 0), 0, true, [], null, ShiftType.Split,
            [new(0, new(8, 0), 0, new(12, 0)), new(0, new(13, 0), 0, new(17, 0))]);
        var flexibleShift = ShiftDefinition.Create(company, Guid.NewGuid(), 1, "FLEX", "Flexible shift",
            new(9, 0), new(17, 0), 0, true, [], null, ShiftType.Flexible, null, SchedulingMode.FlexibleDuration,
            null, new FlexibleSettingsInput(420, new(8, 0), new(11, 0), new(18, 0)));
        var shifts = new Dictionary<Guid, ShiftDefinition>
        {
            [fixedShift.Id] = fixedShift, [splitShift.Id] = splitShift, [flexibleShift.Id] = flexibleShift,
        };
        SchedulePattern Pattern(PatternDayInput day, string? description = null) =>
            SchedulePattern.Create(company, Guid.NewGuid(), 1, "P", "Pattern", SchedulePatternKind.Rotating, 1, true,
                [day], description, shifts);

        Assert.Throws<ArgumentException>(() => Pattern(new(1, null, true, null, null, new(9, 0), new(17, 0), 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, null, new(9, 0), null, 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, null, null, new(17, 0), 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, null, null, null, 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, null, new(9, 0), new(17, 0), 2)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, null, new(9, 0, 30), new(17, 0), 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, null, new(9, 0), new(9, 0), 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, null, new(23, 0), new(23, 0), 1)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, null, new(10, 0), new(12, 15), 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, splitShift.Id, false, null, null, new(9, 0), new(17, 0), 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, flexibleShift.Id, false, null, null, new(9, 0), new(17, 0), 0)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, new string('N', 101), null)));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false, null, new string('L', 201))));
        Assert.Throws<ArgumentException>(() => Pattern(new(1, fixedShift.Id, false), new string('D', 501)));
        Assert.Throws<ArgumentException>(() => SchedulePattern.Create(company, Guid.NewGuid(), 1, "P", "Pattern",
            SchedulePatternKind.Rotating, 1, true, [new(1, fixedShift.Id, false)], null,
            new Dictionary<Guid, ShiftDefinition>()));
        Assert.Throws<ArgumentException>(() => SchedulePattern.Create(company, Guid.NewGuid(), 1, "P", "Pattern",
            SchedulePatternKind.Rotating, 1, true, [new(1, fixedShift.Id, false, null, null, new(9, 0), new(17, 0), 0)],
            null));
    }
}
