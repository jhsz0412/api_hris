namespace Scheduling.Domain;

public sealed record ShiftBreakInput(int StartMinute, int EndMinute, bool IsPaid);
public sealed record ShiftInterval(DateTimeOffset Start, DateTimeOffset End);
public sealed record ResolvedBreak(ShiftInterval Interval, bool IsPaid);
public sealed record ResolvedShift(DateOnly WorkDate, string TimeZoneId, ShiftInterval Interval,
    IReadOnlyList<ShiftInterval> UnpaidBreaks, int ExpectedMinutes, IReadOnlyList<ResolvedBreak> Breaks);

public sealed class ShiftDefinition
{
    private ShiftDefinition() { }
    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid ShiftId { get; private init; }
    public int Version { get; private init; }
    public string Code { get; private init; } = "";
    public string Name { get; private init; } = "";
    public TimeOnly StartTime { get; private init; }
    public TimeOnly EndTime { get; private init; }
    public int EndDayOffset { get; private init; }
    public bool IsActive { get; private init; }
    public bool IsCurrent { get; private set; } = true;
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public List<ShiftBreak> Breaks { get; private set; } = [];

    public int DurationMinutes => (int)(EndTime - TimeOnly.MinValue).TotalMinutes +
        EndDayOffset * 1440 - (int)(StartTime - TimeOnly.MinValue).TotalMinutes;
    public int ExpectedMinutes => DurationMinutes - Breaks.Where(item => !item.IsPaid).Sum(item => item.EndMinute - item.StartMinute);

    public static ShiftDefinition Create(Guid companyId, Guid shiftId, int version, string code, string name,
        TimeOnly start, TimeOnly end, int endDayOffset, bool active, IEnumerable<ShiftBreakInput> breaks)
    {
        code = code?.Trim().ToUpperInvariant() ?? "";
        name = name?.Trim() ?? "";
        if (code.Length is < 1 or > 30 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new ArgumentException("Use a shift code of up to 30 letters, digits, dots, underscores or hyphens.");
        if (name.Length is < 1 or > 100) throw new ArgumentException("Enter a shift name of up to 100 characters.");
        if (start.Ticks % TimeSpan.TicksPerMinute != 0 || end.Ticks % TimeSpan.TicksPerMinute != 0)
            throw new ArgumentException("Shift times must use whole minutes.");
        var shift = new ShiftDefinition { CompanyId = companyId, ShiftId = shiftId, Version = version,
            Code = code, Name = name, StartTime = start, EndTime = end, EndDayOffset = endDayOffset, IsActive = active };
        if (endDayOffset is not (0 or 1) || shift.DurationMinutes is <= 0 or >= 1440)
            throw new ArgumentException("A shift must last more than zero and less than 24 hours.");
        var previousEnd = 0;
        foreach (var item in breaks.OrderBy(item => item.StartMinute))
        {
            if (item.StartMinute < previousEnd || item.EndMinute <= item.StartMinute || item.EndMinute > shift.DurationMinutes)
                throw new ArgumentException("Breaks must be within the shift and must not overlap.");
            shift.Breaks.Add(new ShiftBreak(companyId, shift.Id, item.StartMinute, item.EndMinute, item.IsPaid));
            previousEnd = item.EndMinute;
        }
        return shift;
    }

    public void Retire() => IsCurrent = false;

    public ResolvedShift Resolve(DateOnly workDate, TimeZoneInfo zone)
    {
        var start = workDate.ToDateTime(StartTime);
        if (workDate == DateOnly.MaxValue && EndDayOffset == 1)
            throw new ArgumentException("This overnight shift extends past the supported date range.");
        DateTimeOffset Convert(DateTime local)
        {
            if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
                throw new ArgumentException($"Local time {local:yyyy-MM-dd HH:mm} is ambiguous or nonexistent in {zone.Id}.");
            return new DateTimeOffset(local, zone.GetUtcOffset(local));
        }
        var interval = new ShiftInterval(Convert(start), Convert(start.AddMinutes(DurationMinutes)));
        var elapsed = (interval.End - interval.Start).TotalMinutes;
        if (elapsed is <= 0 or >= 1440)
            throw new ArgumentException("The dated shift must last more than zero and less than 24 elapsed hours.");
        var resolvedBreaks = Breaks.OrderBy(item => item.StartMinute).Select(item =>
            new ResolvedBreak(new ShiftInterval(Convert(start.AddMinutes(item.StartMinute)), Convert(start.AddMinutes(item.EndMinute))), item.IsPaid)).ToArray();
        var expected = elapsed -
            resolvedBreaks.Where(item => !item.IsPaid).Sum(item => (item.Interval.End - item.Interval.Start).TotalMinutes);
        return new(workDate, zone.Id, interval, resolvedBreaks.Where(item => !item.IsPaid).Select(item => item.Interval).ToArray(), (int)expected, resolvedBreaks);
    }
}

public sealed class ShiftBreak(Guid companyId, Guid shiftDefinitionId, int startMinute, int endMinute, bool isPaid)
{
    public Guid CompanyId { get; private init; } = companyId;
    public Guid ShiftDefinitionId { get; private init; } = shiftDefinitionId;
    public int StartMinute { get; private init; } = startMinute;
    public int EndMinute { get; private init; } = endMinute;
    public bool IsPaid { get; private init; } = isPaid;
}
