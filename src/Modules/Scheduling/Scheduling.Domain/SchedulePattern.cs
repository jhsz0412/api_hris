namespace Scheduling.Domain;

public enum SchedulePatternKind { Weekly = 1, Rotating = 2 }

public sealed record PatternDayInput(int DayNumber, Guid? ShiftRevisionId, bool IsRest);

public sealed class SchedulePattern
{
    private SchedulePattern() { }
    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid PatternId { get; private init; }
    public int Version { get; private init; }
    public string Code { get; private init; } = "";
    public string Name { get; private init; } = "";
    public SchedulePatternKind Kind { get; private init; }
    public int CycleLength { get; private init; }
    public bool IsActive { get; private init; }
    public bool IsCurrent { get; private set; } = true;
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public List<SchedulePatternDay> Days { get; private set; } = [];

    public static SchedulePattern Create(Guid companyId, Guid patternId, int version, string code, string name,
        SchedulePatternKind kind, int cycleLength, bool active, IEnumerable<PatternDayInput> days)
    {
        code = code?.Trim().ToUpperInvariant() ?? "";
        name = name?.Trim() ?? "";
        if (code.Length is < 1 or > 30 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new ArgumentException("Use a pattern code of up to 30 letters, digits, dots, underscores or hyphens.");
        if (name.Length is < 1 or > 100) throw new ArgumentException("Enter a pattern name of up to 100 characters.");
        if (!Enum.IsDefined(kind) || cycleLength is < 1 or > 56 || kind == SchedulePatternKind.Weekly && cycleLength != 7)
            throw new ArgumentException("Weekly patterns have seven days. Rotating patterns can have 1 to 56 days.");
        var ordered = days.OrderBy(day => day.DayNumber).ToArray();
        if (!ordered.Select(day => day.DayNumber).SequenceEqual(Enumerable.Range(1, cycleLength)) ||
            ordered.Any(day => day.IsRest == day.ShiftRevisionId.HasValue || day.ShiftRevisionId == Guid.Empty))
            throw new ArgumentException("Every cycle day needs exactly one shift or an explicit rest day.");
        var pattern = new SchedulePattern { CompanyId = companyId, PatternId = patternId, Version = version, Code = code,
            Name = name, Kind = kind, CycleLength = cycleLength, IsActive = active };
        pattern.Days.AddRange(ordered.Select(day => new SchedulePatternDay(companyId, pattern.Id, day.DayNumber, day.ShiftRevisionId)));
        return pattern;
    }

    public int CycleDay(DateOnly date, DateOnly anchor)
    {
        var offset = (date.DayNumber - anchor.DayNumber) % CycleLength;
        return (offset + CycleLength) % CycleLength + 1;
    }

    public void Retire() => IsCurrent = false;
}

public sealed class SchedulePatternDay(Guid companyId, Guid patternVersionId, int dayNumber, Guid? shiftRevisionId)
{
    public Guid CompanyId { get; private init; } = companyId;
    public Guid PatternVersionId { get; private init; } = patternVersionId;
    public int DayNumber { get; private init; } = dayNumber;
    public Guid? ShiftRevisionId { get; private init; } = shiftRevisionId;
}
