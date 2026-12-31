namespace Scheduling.Domain;

public enum SchedulePatternKind { Weekly = 1, Rotating = 2 }

public sealed record PatternDayInput(int DayNumber, Guid? ShiftRevisionId, bool IsRest,
    string? LineName = null, string? Location = null, TimeOnly? StartTimeOverride = null,
    TimeOnly? EndTimeOverride = null, int? EndDayOffsetOverride = null, Guid? WorkLocationId = null);

public sealed class SchedulePattern
{
    private SchedulePattern() { }
    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid PatternId { get; private init; }
    public int Version { get; private init; }
    public string Code { get; private init; } = "";
    public string Name { get; private init; } = "";
    public string Description { get; private init; } = "";
    public SchedulePatternKind Kind { get; private init; }
    public int CycleLength { get; private init; }
    public bool IsActive { get; private init; }
    public bool IsGenerated { get; private init; }
    public bool IsCurrent { get; private set; } = true;
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public List<SchedulePatternDay> Days { get; private set; } = [];

    public static SchedulePattern Create(Guid companyId, Guid patternId, int version, string code, string name,
        SchedulePatternKind kind, int cycleLength, bool active, IEnumerable<PatternDayInput> days,
        string? description = null, IReadOnlyDictionary<Guid, ShiftDefinition>? shifts = null, bool generated = false)
    {
        code = code?.Trim().ToUpperInvariant() ?? "";
        name = name?.Trim() ?? "";
        description = description?.Trim() ?? "";
        if (code.Length is < 1 or > 30 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new ArgumentException("Use a pattern code of up to 30 letters, digits, dots, underscores or hyphens.");
        if (name.Length is < 1 or > 100) throw new ArgumentException("Enter a pattern name of up to 100 characters.");
        if (description.Length > 500) throw new ArgumentException("Enter a pattern description of up to 500 characters.");
        if (!Enum.IsDefined(kind) || cycleLength is < 1 or > 56 || kind == SchedulePatternKind.Weekly && cycleLength != 7)
            throw new ArgumentException("Weekly patterns have seven days. Rotating patterns can have 1 to 56 days.");
        var ordered = days.OrderBy(day => day.DayNumber).ToArray();
        if (!ordered.Select(day => day.DayNumber).SequenceEqual(Enumerable.Range(1, cycleLength)) ||
            ordered.Any(day => day.IsRest == day.ShiftRevisionId.HasValue || day.ShiftRevisionId == Guid.Empty))
            throw new ArgumentException("Every cycle day needs exactly one shift or an explicit rest day.");
        var pattern = new SchedulePattern { CompanyId = companyId, PatternId = patternId, Version = version, Code = code,
            Name = name, Description = description, Kind = kind, CycleLength = cycleLength, IsActive = active,
            IsGenerated = generated };
        foreach (var day in ordered)
        {
            var lineName = day.LineName?.Trim() ?? "";
            var location = day.Location?.Trim() ?? "";
            if (lineName.Length > 100) throw new ArgumentException("Enter a line name of up to 100 characters.");
            if (location.Length > 200) throw new ArgumentException("Enter a location of up to 200 characters.");
            ShiftDefinition? shift = null;
            if (day.ShiftRevisionId is Guid shiftId && shifts is not null &&
                !shifts.TryGetValue(shiftId, out shift))
                throw new ArgumentException("A shift revision does not belong to this company.");
            TimeOnly? startOverride = null;
            TimeOnly? endOverride = null;
            int? offsetOverride = null;
            var hasStart = day.StartTimeOverride.HasValue;
            var hasEnd = day.EndTimeOverride.HasValue;
            var hasOffset = day.EndDayOffsetOverride.HasValue;
            if (day.IsRest)
            {
                if (hasStart || hasEnd || hasOffset)
                    throw new ArgumentException("Rest days cannot have time overrides.");
            }
            else if (hasStart || hasEnd || hasOffset)
            {
                if (!hasStart || !hasEnd)
                    throw new ArgumentException("Time overrides require both a start and end time.");
                var offset = day.EndDayOffsetOverride ?? 0;
                if (offset is not (0 or 1))
                    throw new ArgumentException("Time override end day offset must be 0 or 1.");
                if (shift is null)
                    throw new ArgumentException("A shift revision is required to validate time overrides.");
                shift.ValidateTimeOverride(day.StartTimeOverride!.Value, day.EndTimeOverride!.Value, offset);
                startOverride = day.StartTimeOverride;
                endOverride = day.EndTimeOverride;
                offsetOverride = offset;
            }
            pattern.Days.Add(new SchedulePatternDay(companyId, pattern.Id, day.DayNumber, day.ShiftRevisionId,
                lineName, location, startOverride, endOverride, offsetOverride,
                shift?.Code, shift?.Name, shift?.ShiftType, shift?.SchedulingMode, day.WorkLocationId));
        }
        return pattern;
    }

    public int CycleDay(DateOnly date, DateOnly anchor)
    {
        var offset = (date.DayNumber - anchor.DayNumber) % CycleLength;
        return (offset + CycleLength) % CycleLength + 1;
    }

    public void Retire() => IsCurrent = false;
}

public sealed class SchedulePatternDay(Guid companyId, Guid patternVersionId, int dayNumber, Guid? shiftRevisionId,
    string lineName, string location, TimeOnly? startTimeOverride, TimeOnly? endTimeOverride,
    int? endDayOffsetOverride, string? shiftCodeSnapshot, string? shiftNameSnapshot,
    ShiftType? shiftTypeSnapshot, SchedulingMode? schedulingModeSnapshot, Guid? workLocationId)
{
    public Guid CompanyId { get; private init; } = companyId;
    public Guid PatternVersionId { get; private init; } = patternVersionId;
    public int DayNumber { get; private init; } = dayNumber;
    public Guid? ShiftRevisionId { get; private init; } = shiftRevisionId;
    public string LineName { get; private init; } = lineName;
    public string Location { get; private init; } = location;
    public Guid? WorkLocationId { get; private init; } = workLocationId;
    public TimeOnly? StartTimeOverride { get; private init; } = startTimeOverride;
    public TimeOnly? EndTimeOverride { get; private init; } = endTimeOverride;
    public int? EndDayOffsetOverride { get; private init; } = endDayOffsetOverride;
    public string? ShiftCodeSnapshot { get; private init; } = shiftCodeSnapshot;
    public string? ShiftNameSnapshot { get; private init; } = shiftNameSnapshot;
    public ShiftType? ShiftTypeSnapshot { get; private init; } = shiftTypeSnapshot;
    public SchedulingMode? SchedulingModeSnapshot { get; private init; } = schedulingModeSnapshot;
}
