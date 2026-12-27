namespace Leave.Domain;

public enum LeaveDayPortion
{
    Full = 1,
    Half = 2,
    Morning = 3,
    Afternoon = 4
}

public sealed record LeaveDaySelection(DateOnly Date, LeaveDayPortion Portion);

public sealed record LeaveCalculatedDay(DateOnly Date, LeaveDayPortion Portion, decimal Days);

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

    // Rotating and overnight schedules are owned by Scheduling. This calculator only supports
    // company-local full and half days on eligible working days in the company workweek.
    public static LeaveCalculation Calculate(LeaveCalendar calendar, DateOnly startDate, DateOnly endDate,
        IEnumerable<LeaveDaySelection>? selections, decimal? maximumDaysPerRequest)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        if (startDate == default || endDate == default)
            throw new ArgumentException("Start and end dates are required.");
        if (endDate < startDate)
            throw new ArgumentException("The end date cannot be before the start date.");
        if (endDate.DayNumber - startDate.DayNumber + 1 > MaximumRangeDays)
            throw new ArgumentException($"A leave request cannot span more than {MaximumRangeDays} calendar days.");

        var selected = (selections ?? []).ToArray();
        var days = new List<LeaveCalculatedDay>();
        if (selected.Length == 0)
        {
            for (var day = startDate.DayNumber; day <= endDate.DayNumber; day++)
            {
                var date = DateOnly.FromDayNumber(day);
                if (calendar.IsWorkingDay(date))
                    days.Add(new LeaveCalculatedDay(date, LeaveDayPortion.Full, PortionDays(LeaveDayPortion.Full)));
            }
        }
        else
        {
            var seen = new HashSet<DateOnly>();
            foreach (var item in selected)
            {
                if (!Enum.IsDefined(item.Portion))
                    throw new ArgumentException("Unsupported leave day portion.");
                if (item.Date < startDate || item.Date > endDate)
                    throw new ArgumentException($"Selected date {item.Date:yyyy-MM-dd} is outside the requested date range.");
                if (!seen.Add(item.Date))
                    throw new ArgumentException($"Selected date {item.Date:yyyy-MM-dd} is listed more than once.");
                if (!calendar.IsWorkingDay(item.Date))
                    throw new ArgumentException($"Selected date {item.Date:yyyy-MM-dd} is not an eligible working day.");
                days.Add(new LeaveCalculatedDay(item.Date, item.Portion, PortionDays(item.Portion)));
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
    }
}
