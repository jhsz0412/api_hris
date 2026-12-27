using Scheduling.Domain;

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
}
