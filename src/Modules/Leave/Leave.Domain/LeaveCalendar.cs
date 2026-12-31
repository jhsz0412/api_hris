namespace Leave.Domain;

public sealed class CompanyWorkweek : ICompanyLeaveRecord
{
    public Guid CompanyId { get; set; }
    public bool Monday { get; set; } = true;
    public bool Tuesday { get; set; } = true;
    public bool Wednesday { get; set; } = true;
    public bool Thursday { get; set; } = true;
    public bool Friday { get; set; } = true;
    public bool Saturday { get; set; }
    public bool Sunday { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static CompanyWorkweek Default(Guid companyId) => new() { CompanyId = companyId };

    public void Update(bool monday, bool tuesday, bool wednesday, bool thursday, bool friday, bool saturday, bool sunday)
    {
        Monday = monday;
        Tuesday = tuesday;
        Wednesday = wednesday;
        Thursday = thursday;
        Friday = friday;
        Saturday = saturday;
        Sunday = sunday;
        Validate();
    }

    public void Validate()
    {
        if (!HasWorkingDay) throw new ArgumentException("A working calendar must include at least one working day.");
    }

    public bool HasWorkingDay => Monday || Tuesday || Wednesday || Thursday || Friday || Saturday || Sunday;

    public bool IsWorkingDay(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => Monday,
        DayOfWeek.Tuesday => Tuesday,
        DayOfWeek.Wednesday => Wednesday,
        DayOfWeek.Thursday => Thursday,
        DayOfWeek.Friday => Friday,
        DayOfWeek.Saturday => Saturday,
        DayOfWeek.Sunday => Sunday,
        _ => false
    };
}

public sealed class LeaveHoliday : ICompanyLeaveRecord
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateOnly Date { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Name = Name?.Trim() ?? string.Empty;
        if (Date == default) throw new ArgumentException("A holiday date is required.");
        if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("A holiday name is required.");
        if (Name.Length > 100) throw new ArgumentException("A holiday name must be at most 100 characters.");
    }
}

public sealed class LeaveCalendar
{
    private readonly bool[] workingDays;
    private readonly HashSet<DateOnly> holidays;
    private readonly Dictionary<DateOnly, LeaveScheduledDay>? scheduledDays;

    private LeaveCalendar(bool[] workingDays, DateOnly[] holidayDates, string timeZoneId, DateOnly localToday)
    {
        this.workingDays = workingDays;
        holidays = [.. holidayDates];
        TimeZoneId = timeZoneId;
        LocalToday = localToday;
    }

    public string TimeZoneId { get; }
    public DateOnly LocalToday { get; }

    private LeaveCalendar(IEnumerable<LeaveScheduledDay> schedule, string timeZoneId, DateOnly localToday)
    {
        scheduledDays = schedule.ToDictionary(day => day.Date);
        workingDays = [];
        holidays = scheduledDays.Values.Where(day => day.Holiday).Select(day => day.Date).ToHashSet();
        TimeZoneId = timeZoneId;
        LocalToday = localToday;
    }

    public static LeaveCalendar FromSchedule(IEnumerable<LeaveScheduledDay> schedule, string timeZoneId, DateOnly localToday) =>
        new(schedule, timeZoneId, localToday);

    // Missing calendar coverage fails closed instead of assuming a default Monday-Friday week.
    public static LeaveCalendar Create(CompanyWorkweek? workweek, IEnumerable<DateOnly> holidayDates,
        string timeZoneId, DateOnly localToday)
    {
        if (workweek is null)
            throw new InvalidOperationException("Working calendar coverage is missing for this company.");
        workweek.Validate();
        if (string.IsNullOrWhiteSpace(timeZoneId))
            throw new InvalidOperationException("The company time zone is not configured.");
        if (localToday == default)
            throw new ArgumentException("The company local date is required.");
        bool[] days =
        [
            workweek.Sunday, workweek.Monday, workweek.Tuesday, workweek.Wednesday,
            workweek.Thursday, workweek.Friday, workweek.Saturday
        ];
        return new LeaveCalendar(days, holidayDates.Distinct().ToArray(), timeZoneId.Trim(), localToday);
    }

    public bool IsHoliday(DateOnly date) => holidays.Contains(date);

    public bool IsWorkingDay(DateOnly date) => scheduledDays is not null
        ? scheduledDays.TryGetValue(date, out var day) && day.Working && (day.Legacy || day.Intervals.Length > 0)
        : workingDays[(int)date.DayOfWeek] && !holidays.Contains(date);

    public void RequireCoverage(DateOnly from, DateOnly to)
    {
        if (scheduledDays is null) return;
        for (var number = from.DayNumber; number <= to.DayNumber; number++)
        {
            var date = DateOnly.FromDayNumber(number);
            if (!scheduledDays.TryGetValue(date, out var day) || day.Missing)
                throw new InvalidOperationException($"Working calendar coverage is missing on {date:yyyy-MM-dd}.");
        }
    }

    public LeaveCalculatedDay Cover(DateOnly date, LeaveDayPortion portion)
    {
        var amount = LeaveCalculator.PortionDays(portion);
        if (scheduledDays is null) return new(date, portion, amount);
        var day = scheduledDays[date];
        var intervals = day.Intervals;
        if (!day.Legacy && portion != LeaveDayPortion.Full)
        {
            if (portion == LeaveDayPortion.Half) throw new ArgumentException("Choose the first or second half of the shift.");
            var zone = TimeZoneInfo.FindSystemTimeZoneById(day.TimeZoneId ?? TimeZoneId);
            var firstHalfTicks = intervals.Sum(item => (item.End - item.Start).Ticks) / 2;
            var covered = new List<LeaveCoveredInterval>();
            long previous = 0;
            foreach (var item in intervals)
            {
                var length = (item.End - item.Start).Ticks;
                var midpoint = Math.Clamp(firstHalfTicks - previous, 0, length);
                if (portion == LeaveDayPortion.Morning && midpoint > 0)
                    covered.Add(new(item.Start, TimeZoneInfo.ConvertTime(item.Start.AddTicks(midpoint), zone)));
                else if (portion == LeaveDayPortion.Afternoon && midpoint < length)
                    covered.Add(new(TimeZoneInfo.ConvertTime(item.Start.AddTicks(midpoint), zone), item.End));
                previous += length;
            }
            intervals = covered.ToArray();
        }
        return new(date, portion, amount, day.Revision, day.TimeZoneId, intervals,
            day.Legacy ? null : (int)intervals.Sum(item => (item.End - item.Start).TotalMinutes));
    }

    public LeaveCalculatedDay CoverHourly(LeaveDaySelection selection)
    {
        if (scheduledDays is null || !scheduledDays.TryGetValue(selection.Date, out var day) ||
            day.Legacy || day.Intervals.Length == 0 || day.ExpectedMinutes <= 0)
            throw new ArgumentException("Hourly leave requires published working hours for the selected work date.");
        if (selection.StartsAtLocal is not DateTime start || selection.EndsAtLocal is not DateTime end || start >= end)
            throw new ArgumentException("Choose both local times for hourly leave, with the end after the start.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(day.TimeZoneId ?? TimeZoneId);
        DateTimeOffset Resolve(DateTime local)
        {
            if (local.Kind != DateTimeKind.Unspecified || local.Ticks % TimeSpan.TicksPerMinute != 0 ||
                zone.IsAmbiguousTime(local) || zone.IsInvalidTime(local))
                throw new ArgumentException("Hourly leave must use unambiguous local times in whole minutes.");
            return new DateTimeOffset(local, zone.GetUtcOffset(local));
        }
        var from = Resolve(start);
        var to = Resolve(end);
        if (from < day.Intervals.Min(item => item.Start) || to > day.Intervals.Max(item => item.End))
            throw new ArgumentException("Hourly leave must be within the published shift's working hours.");
        var covered = day.Intervals.Select(item => new LeaveCoveredInterval(
                item.Start > from ? item.Start : from, item.End < to ? item.End : to))
            .Where(item => item.Start < item.End).ToArray();
        var minutes = (int)covered.Sum(item => (item.End - item.Start).TotalMinutes);
        if (minutes <= 0 || minutes > day.ExpectedMinutes)
            throw new ArgumentException("Hourly leave must cover working minutes within the expected duration of the shift.");
        var days = Math.Max(0.01m, decimal.Round((decimal)minutes / day.ExpectedMinutes, 2, MidpointRounding.AwayFromZero));
        return new(selection.Date, selection.Portion, days, day.Revision, day.TimeZoneId, covered, minutes, start, end);
    }

    public DateOnly[] HolidaysIn(DateOnly startDate, DateOnly endDate) =>
        holidays.Where(date => date >= startDate && date <= endDate).OrderBy(date => date).ToArray();
}
