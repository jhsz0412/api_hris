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
}
