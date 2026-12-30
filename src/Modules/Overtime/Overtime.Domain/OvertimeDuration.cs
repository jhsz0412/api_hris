namespace Overtime.Domain;

public static class OvertimeDuration
{
    public static DateTimeOffset InZone(DateTime local, TimeZoneInfo zone)
    {
        if (local.Kind != DateTimeKind.Unspecified || local.Ticks % TimeSpan.TicksPerMinute != 0 ||
            local.Year is < 1900 or > 9998 || zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            throw new ArgumentException("Enter an unambiguous company-local date and time to the minute.");
        return new(local, zone.GetUtcOffset(local));
    }

    public static OvertimeSegment[] Split(OvertimeWindow window, int breakMinutes, TimeZoneInfo zone,
        OvertimeRules? rules, IReadOnlyDictionary<DateOnly, OvertimeScheduleDay> schedule)
    {
        var gross = (int)(window.End - window.Start).TotalMinutes;
        if (gross is < 1 or > 1440)
            throw new ArgumentException("The end must follow the start by at least one minute and no more than 24 hours.");
        if (breakMinutes < 0 || breakMinutes >= gross)
            throw new ArgumentException("The unpaid break must be shorter than the overtime interval.");
        var net = gross - breakMinutes;
        var minutes = Round(net, rules);
        var result = new List<OvertimeSegment>();
        var elapsed = 0;
        var assigned = 0;
        for (var cursor = window.Start; cursor < window.End;)
        {
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(cursor, zone).DateTime);
            var midnight = InZone(date.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
            var end = window.End < midnight ? window.End : midnight;
            elapsed += (int)(end - cursor).TotalMinutes;
            var cumulative = minutes * elapsed / gross;
            var day = schedule.GetValueOrDefault(date);
            result.Add(new(date, cursor, end, cumulative - assigned, day?.Classification ?? OvertimeWorkClass.MissingSchedule,
                day?.CalendarRevision));
            assigned = cumulative;
            cursor = end;
        }
        return result.ToArray();
    }

    private static int Round(int net, OvertimeRules? rules)
    {
        var step = rules?.RoundingIncrementMinutes ?? 1;
        return rules?.Rounding switch
        {
            OvertimeRounding.Down => net / step * step,
            OvertimeRounding.Nearest => (net * 2 + step) / (2 * step) * step,
            OvertimeRounding.Up => (net + step - 1) / step * step,
            _ => net
        };
    }
}
