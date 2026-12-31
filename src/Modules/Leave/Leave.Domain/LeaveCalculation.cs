namespace Leave.Domain;

public enum LeaveDayPortion
{
    Full = 1,
    Half = 2,
    Morning = 3,
    Afternoon = 4,
    Hourly = 5
}

public sealed record LeaveDaySelection(DateOnly Date, LeaveDayPortion Portion,
    DateTime? StartsAtLocal = null, DateTime? EndsAtLocal = null);

public sealed record LeaveCoveredInterval(DateTimeOffset Start, DateTimeOffset End);

public sealed record LeaveCalculatedDay(DateOnly Date, LeaveDayPortion Portion, decimal Days,
    string? CalendarRevision = null, string? CalendarTimeZoneId = null, LeaveCoveredInterval[]? CoveredIntervals = null,
    int? CoveredMinutes = null, DateTime? StartsAtLocal = null, DateTime? EndsAtLocal = null);

public sealed record LeaveScheduledDay(DateOnly Date, bool Working, bool Holiday, bool Missing, bool Legacy,
    string? Revision, string? TimeZoneId, LeaveCoveredInterval[] Intervals, int ExpectedMinutes = 0);

public sealed record LeaveCalculation(DateOnly StartDate, DateOnly EndDate, decimal TotalDays, LeaveCalculatedDay[] Days);

public static class LeaveCalculator
{
    public const int MaximumRangeDays = 366;

    public static decimal PortionDays(LeaveDayPortion portion) => portion switch
    {
        LeaveDayPortion.Full => 1m,
        LeaveDayPortion.Half or LeaveDayPortion.Morning or LeaveDayPortion.Afternoon => 0.5m,
        _ => throw new ArgumentException("Unsupported leave day portion.")
    };

    public static LeaveCalculation Calculate(LeaveCalendar calendar, DateOnly startDate, DateOnly endDate,
        IEnumerable<LeaveDaySelection>? selections, decimal? maximumDaysPerRequest, LeaveType? policy = null)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        if (startDate == default || endDate == default)
            throw new ArgumentException("Start and end dates are required.");
        if (endDate < startDate)
            throw new ArgumentException("The end date cannot be before the start date.");
        if (endDate.DayNumber - startDate.DayNumber + 1 > MaximumRangeDays)
            throw new ArgumentException($"A leave request cannot span more than {MaximumRangeDays} calendar days.");
        calendar.RequireCoverage(startDate, endDate);

        var selected = (selections ?? []).ToArray();
        var days = new List<LeaveCalculatedDay>();
        if (selected.Length == 0)
        {
            if (policy is { AllowFullDay: false }) throw new ArgumentException("This leave type requires explicit partial-day selections.");
            for (var day = startDate.DayNumber; day <= endDate.DayNumber; day++)
            {
                var date = DateOnly.FromDayNumber(day);
                if (calendar.IsWorkingDay(date))
                    days.Add(calendar.Cover(date, LeaveDayPortion.Full));
            }
        }
        else
        {
            var seen = new HashSet<DateOnly>();
            foreach (var item in selected)
            {
                if (!Enum.IsDefined(item.Portion))
                    throw new ArgumentException("Unsupported leave day portion.");
                if (item.Portion switch
                {
                    LeaveDayPortion.Full => policy is { AllowFullDay: false },
                    LeaveDayPortion.Hourly => policy is not { AllowHourly: true },
                    _ => policy is { AllowHalfDay: false }
                })
                    throw new ArgumentException("The selected leave portion is disabled by this policy.");
                if (item.Date < startDate || item.Date > endDate)
                    throw new ArgumentException($"Selected date {item.Date:yyyy-MM-dd} is outside the requested date range.");
                if (!seen.Add(item.Date))
                    throw new ArgumentException($"Selected date {item.Date:yyyy-MM-dd} is listed more than once.");
                if (!calendar.IsWorkingDay(item.Date))
                    throw new ArgumentException($"Selected date {item.Date:yyyy-MM-dd} is not an eligible working day.");
                days.Add(item.Portion == LeaveDayPortion.Hourly ? calendar.CoverHourly(item) : calendar.Cover(item.Date, item.Portion));
            }
            days.Sort((left, right) => left.Date.CompareTo(right.Date));
        }

        var total = days.Sum(day => day.Days);
        if (total <= 0m)
            throw new ArgumentException("A leave request must include at least one eligible working day.");
        if (maximumDaysPerRequest is { } maximum && total > maximum)
            throw new ArgumentException($"The request exceeds the maximum of {maximum:0.##} days allowed for this leave type.");
        return new LeaveCalculation(startDate, endDate, total, [.. days]);
    }

    public static void ValidateNotice(LeaveType leaveType, DateOnly startDate, LeaveCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(leaveType);
        ArgumentNullException.ThrowIfNull(calendar);
        var earliest = calendar.LocalToday.AddDays(leaveType.MinimumNoticeDays);
        if (startDate < earliest)
        {
            throw new ArgumentException(leaveType.MinimumNoticeDays == 0
                ? "The leave start date cannot be before today in the company time zone."
                : $"This leave type requires at least {leaveType.MinimumNoticeDays} calendar day(s) notice. The earliest start date is {earliest:yyyy-MM-dd}.");
        }
        if (leaveType.MaximumAdvanceDays is int advance && startDate.DayNumber - calendar.LocalToday.DayNumber > advance)
            throw new ArgumentException($"This leave type can be filed at most {advance} calendar days before the start date.");
    }
}
