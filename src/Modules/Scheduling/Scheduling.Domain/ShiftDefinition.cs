namespace Scheduling.Domain;

public enum ShiftType { Day = 1, Mid = 2, Night = 3, Split = 4, Flexible = 5 }
public enum SchedulingMode { Fixed = 1, FlexibleCore = 2, FlexibleDuration = 3 }
public enum FlexibleBreakRule { Fixed = 1, Flexible = 2 }

public sealed record ShiftBreakInput(int StartMinute, int EndMinute, bool IsPaid);
public sealed record ShiftSegmentInput(int StartDayOffset, TimeOnly StartTime, int EndDayOffset, TimeOnly EndTime);
public sealed record GracePeriodInput(bool Enabled, int Minutes, bool StartFromGrace, int PreCaptureMinutes, int PostCaptureMinutes);
public sealed record FlexibleSettingsInput(int RequiredNetMinutes, TimeOnly EarliestTimeIn, TimeOnly LatestTimeIn,
    TimeOnly LatestTimeOut, FlexibleBreakRule BreakRule = FlexibleBreakRule.Fixed, TimeOnly? CoreStart = null, TimeOnly? CoreEnd = null);
public sealed record ShiftInterval(DateTimeOffset Start, DateTimeOffset End);
public sealed record ResolvedBreak(ShiftInterval Interval, bool IsPaid, bool IsSegmentGap = false);
public sealed record GracePeriodPreview(bool Enabled, int Minutes, bool StartFromGrace, int PreCaptureMinutes,
    int PostCaptureMinutes, DateTimeOffset CaptureStart, DateTimeOffset CaptureEnd, DateTimeOffset? GraceUntil);
public sealed record ResolvedFlexibleWindow(DateTimeOffset EarliestTimeIn, DateTimeOffset LatestTimeIn,
    DateTimeOffset LatestTimeOut, DateTimeOffset? CoreStart, DateTimeOffset? CoreEnd, int RequiredNetMinutes, FlexibleBreakRule BreakRule);
public sealed record ResolvedShift(DateOnly WorkDate, string TimeZoneId, ShiftInterval Interval,
    IReadOnlyList<ShiftInterval> UnpaidBreaks, int ExpectedMinutes, IReadOnlyList<ResolvedBreak> Breaks,
    SchedulingMode SchedulingMode = SchedulingMode.Fixed, GracePeriodPreview? GracePeriod = null,
    ResolvedFlexibleWindow? Flexible = null);

public sealed class ShiftDefinition
{
    private ShiftDefinition() { }
    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid ShiftId { get; private init; }
    public int Version { get; private init; }
    public string Code { get; private init; } = "";
    public string Name { get; private init; } = "";
    public string Description { get; private init; } = "";
    public ShiftType ShiftType { get; private init; } = ShiftType.Day;
    public TimeOnly StartTime { get; private init; }
    public TimeOnly EndTime { get; private init; }
    public int EndDayOffset { get; private init; }
    public bool IsActive { get; private init; }
    public SchedulingMode SchedulingMode { get; private set; } = SchedulingMode.Fixed;
    public bool GracePeriodEnabled { get; private set; }
    public int GracePeriodMinutes { get; private set; }
    public bool StartFromGrace { get; private set; }
    public int PreCaptureMinutes { get; private set; }
    public int PostCaptureMinutes { get; private set; }
    public int? RequiredNetMinutes { get; private set; }
    public TimeOnly? EarliestTimeIn { get; private set; }
    public TimeOnly? LatestTimeIn { get; private set; }
    public TimeOnly? LatestTimeOut { get; private set; }
    public TimeOnly? CoreStart { get; private set; }
    public TimeOnly? CoreEnd { get; private set; }
    public FlexibleBreakRule BreakRule { get; private set; } = FlexibleBreakRule.Fixed;
    public bool IsCurrent { get; private set; } = true;
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public List<ShiftBreak> Breaks { get; private set; } = [];
    public List<ShiftSegment> Segments { get; private set; } = [];

    private int StartMinuteOfDay => (int)(StartTime - TimeOnly.MinValue).TotalMinutes;
    private int EndMinuteFromWorkDate => (int)(EndTime - TimeOnly.MinValue).TotalMinutes + EndDayOffset * 1440;
    private int SpanMinutes => EndMinuteFromWorkDate - StartMinuteOfDay;

    public int GrossMinutes => Segments.Count > 0
        ? Segments.OrderBy(item => item.StartMinute).Sum(item => item.EndMinute - item.StartMinute)
        : SpanMinutes;
    public int DurationMinutes => GrossMinutes;
    public int BreakMinutes => Breaks.Sum(item => item.EndMinute - item.StartMinute);
    public int UnpaidBreakMinutes => Breaks.Where(item => !item.IsPaid).Sum(item => item.EndMinute - item.StartMinute);
    public int ExpectedMinutes => SchedulingMode == SchedulingMode.Fixed
        ? GrossMinutes - UnpaidBreakMinutes
        : RequiredNetMinutes ?? (GrossMinutes - UnpaidBreakMinutes);

    public static ShiftDefinition Create(Guid companyId, Guid shiftId, int version, string code, string name,
        TimeOnly start, TimeOnly end, int endDayOffset, bool active, IEnumerable<ShiftBreakInput> breaks,
        string? description = null, ShiftType shiftType = ShiftType.Day, IEnumerable<ShiftSegmentInput>? segments = null,
        SchedulingMode schedulingMode = SchedulingMode.Fixed, GracePeriodInput? gracePeriod = null,
        FlexibleSettingsInput? flexible = null)
    {
        code = code?.Trim().ToUpperInvariant() ?? "";
        name = name?.Trim() ?? "";
        description = description?.Trim() ?? "";
        if (code.Length is < 1 or > 30 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new ArgumentException("Use a shift code of up to 30 letters, digits, dots, underscores or hyphens.");
        if (name.Length is < 1 or > 100) throw new ArgumentException("Enter a shift name of up to 100 characters.");
        if (description.Length > 500) throw new ArgumentException("Enter a shift description of up to 500 characters.");
        if (!Enum.IsDefined(shiftType)) throw new ArgumentException("Select a valid shift type.");
        if (start.Ticks % TimeSpan.TicksPerMinute != 0 || end.Ticks % TimeSpan.TicksPerMinute != 0)
            throw new ArgumentException("Shift times must use whole minutes.");

        var requestedSegments = segments?.ToArray() ?? [];
        if (shiftType == ShiftType.Split)
        {
            if (requestedSegments.Length < 2)
                throw new ArgumentException("Split shifts require at least two working segments.");
            if (requestedSegments.Any(segment => segment.StartDayOffset is < 0 or > 2 || segment.EndDayOffset is < 0 or > 2 ||
                segment.StartTime.Ticks % TimeSpan.TicksPerMinute != 0 || segment.EndTime.Ticks % TimeSpan.TicksPerMinute != 0))
                throw new ArgumentException("Working segments must use whole minutes and day offsets from 0 to 2.");
            var ordered = requestedSegments.Select(segment => new
                {
                    Start = segment.StartDayOffset * 1440 + (int)(segment.StartTime - TimeOnly.MinValue).TotalMinutes,
                    End = segment.EndDayOffset * 1440 + (int)(segment.EndTime - TimeOnly.MinValue).TotalMinutes
                }).OrderBy(segment => segment.Start).ToArray();
            if (ordered.Any(segment => segment.End <= segment.Start))
                throw new ArgumentException("Each working segment must end after it starts.");
            if (ordered[0].Start >= 1440)
                throw new ArgumentException("The first working segment must start on the shift work date.");
            for (var index = 1; index < ordered.Length; index++)
            {
                if (ordered[index].Start <= ordered[index - 1].End)
                    throw new ArgumentException("Working segments must not overlap.");
                if (ordered[index].Start == ordered[index - 1].End)
                    throw new ArgumentException("Split shift segments must have a gap between them.");
            }
            if (ordered[^1].End - ordered[0].Start is <= 0 or >= 1440)
                throw new ArgumentException("A shift must last more than zero and less than 24 hours.");
            start = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(ordered[0].Start % 1440));
            end = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(ordered[^1].End % 1440));
            endDayOffset = ordered[^1].End / 1440;
            if (endDayOffset is not (0 or 1)) throw new ArgumentException("Overnight shifts may end on the next day only.");
        }
        else
        {
            if (requestedSegments.Length > 0)
                throw new ArgumentException("Working segments are only valid for split shifts.");
            if (endDayOffset is not (0 or 1))
                throw new ArgumentException("A shift must last more than zero and less than 24 hours.");
        }

        var shift = new ShiftDefinition { CompanyId = companyId, ShiftId = shiftId, Version = version,
            Code = code, Name = name, Description = description, ShiftType = shiftType, StartTime = start, EndTime = end,
            EndDayOffset = endDayOffset, IsActive = active };
        var duration = shift.SpanMinutes;
        if (duration is <= 0 or >= 1440)
            throw new ArgumentException("A shift must last more than zero and less than 24 hours.");

        if (shiftType == ShiftType.Split)
        {
            foreach (var segment in requestedSegments.OrderBy(segment =>
                segment.StartDayOffset * 1440 + (int)(segment.StartTime - TimeOnly.MinValue).TotalMinutes))
            {
                var segmentStart = segment.StartDayOffset * 1440 + (int)(segment.StartTime - TimeOnly.MinValue).TotalMinutes;
                var segmentEnd = segment.EndDayOffset * 1440 + (int)(segment.EndTime - TimeOnly.MinValue).TotalMinutes;
                shift.Segments.Add(new ShiftSegment(companyId, shift.Id, segmentStart, segmentEnd));
            }
        }

        var workingSegments = shift.EffectiveSegments();
        var previousEnd = 0;
        foreach (var item in breaks.OrderBy(item => item.StartMinute))
        {
            if (item.StartMinute < previousEnd || item.EndMinute <= item.StartMinute || item.EndMinute > duration)
                throw new ArgumentException("Breaks must be within the shift and must not overlap.");
            var absoluteStart = shift.StartMinuteOfDay + item.StartMinute;
            var absoluteEnd = shift.StartMinuteOfDay + item.EndMinute;
            if (!workingSegments.Any(segment => segment.Start <= absoluteStart && absoluteEnd <= segment.End))
                throw new ArgumentException("Breaks must be inside working segments and must not overlap split gaps.");
            shift.Breaks.Add(new ShiftBreak(companyId, shift.Id, item.StartMinute, item.EndMinute, item.IsPaid));
            previousEnd = item.EndMinute;
        }

        if (!Enum.IsDefined(schedulingMode)) throw new ArgumentException("Select a valid scheduling mode.");
        var grace = gracePeriod ?? new GracePeriodInput(false, 0, false, 0, 0);
        if (grace.Minutes is < 0 or > 240) throw new ArgumentException("Grace period minutes must be between 0 and 240.");
        if (grace.Enabled && grace.Minutes == 0) throw new ArgumentException("Enabled grace periods require at least one minute.");
        if (grace.PreCaptureMinutes is < 0 or > 720) throw new ArgumentException("Pre-shift capture window must be between 0 and 720 minutes.");
        if (grace.PostCaptureMinutes is < 0 or > 720) throw new ArgumentException("Post-shift capture window must be between 0 and 720 minutes.");
        if (flexible is not null && !Enum.IsDefined(flexible.BreakRule))
            throw new ArgumentException("Select a valid flexible break rule.");
        if (schedulingMode == SchedulingMode.Fixed)
        {
            if (flexible is not null) throw new ArgumentException("Flexible settings require a flexible scheduling mode.");
            if (shiftType == ShiftType.Flexible) throw new ArgumentException("Flexible shifts require a flexible scheduling mode.");
        }
        else
        {
            if (flexible is null) throw new ArgumentException("Flexible scheduling modes require flexible settings.");
            if (shiftType == ShiftType.Split) throw new ArgumentException("Split shifts require fixed scheduling.");
            TimeOnly[] times = [flexible.EarliestTimeIn, flexible.LatestTimeIn, flexible.LatestTimeOut];
            if (times.Any(time => time.Ticks % TimeSpan.TicksPerMinute != 0))
                throw new ArgumentException("Flexible times must use whole minutes.");
            var earliest = MinuteOf(flexible.EarliestTimeIn);
            var latestIn = MinuteOf(flexible.LatestTimeIn);
            var latestOut = MinuteOf(flexible.LatestTimeOut);
            if (earliest >= latestIn) throw new ArgumentException("Latest time-in must be after earliest time-in.");
            if (latestIn >= latestOut) throw new ArgumentException("Latest time-out must be after latest time-in.");
            if (flexible.RequiredNetMinutes is <= 0 or > 1440)
                throw new ArgumentException("Required net minutes must be between 1 and 1440.");
            var available = latestOut - earliest;
            if (flexible.RequiredNetMinutes > available)
                throw new ArgumentException("Required net minutes cannot exceed the flexible window.");
            if ((flexible.CoreStart is null) != (flexible.CoreEnd is null))
                throw new ArgumentException("Core hours require both a core start and a core end.");
            if (flexible.CoreStart is TimeOnly coreStart && flexible.CoreEnd is TimeOnly coreEnd)
            {
                if (coreStart.Ticks % TimeSpan.TicksPerMinute != 0 || coreEnd.Ticks % TimeSpan.TicksPerMinute != 0)
                    throw new ArgumentException("Core hours must use whole minutes.");
                var coreStartMinute = MinuteOf(coreStart);
                var coreEndMinute = MinuteOf(coreEnd);
                if (coreStartMinute >= coreEndMinute) throw new ArgumentException("Core end time must be after core start time.");
                if (coreStartMinute < earliest || coreEndMinute > latestOut)
                    throw new ArgumentException("Core hours must fall inside the flexible window.");
                if (latestIn > coreStartMinute)
                    throw new ArgumentException("Latest time-in cannot be after core start time.");
            }
            var deduction = flexible.BreakRule == FlexibleBreakRule.Fixed ? shift.UnpaidBreakMinutes : 0;
            if ((long)flexible.RequiredNetMinutes + deduction > available)
                throw new ArgumentException("Required net minutes and fixed unpaid breaks must fit within the flexible window.");
        }

        shift.SchedulingMode = schedulingMode;
        shift.GracePeriodEnabled = grace.Enabled;
        shift.GracePeriodMinutes = grace.Minutes;
        shift.StartFromGrace = grace.StartFromGrace;
        shift.PreCaptureMinutes = grace.PreCaptureMinutes;
        shift.PostCaptureMinutes = grace.PostCaptureMinutes;
        if (flexible is not null)
        {
            shift.RequiredNetMinutes = flexible.RequiredNetMinutes;
            shift.EarliestTimeIn = flexible.EarliestTimeIn;
            shift.LatestTimeIn = flexible.LatestTimeIn;
            shift.LatestTimeOut = flexible.LatestTimeOut;
            shift.CoreStart = flexible.CoreStart;
            shift.CoreEnd = flexible.CoreEnd;
            shift.BreakRule = flexible.BreakRule;
        }
        if (shift.ExpectedMinutes <= 0)
            throw new ArgumentException("Net working minutes must be greater than zero.");
        return shift;
    }

    private static int MinuteOf(TimeOnly time) => (int)(time - TimeOnly.MinValue).TotalMinutes;

    public void Retire() => IsCurrent = false;

    private (int Start, int End)[] EffectiveSegments() => Segments.Count > 0
        ? Segments.OrderBy(item => item.StartMinute).Select(item => (item.StartMinute, item.EndMinute)).ToArray()
        : [(StartMinuteOfDay, EndMinuteFromWorkDate)];

    public ResolvedShift Resolve(DateOnly workDate, TimeZoneInfo zone)
    {
        var segments = EffectiveSegments();
        if (workDate == DateOnly.MaxValue && segments.Any(segment => segment.End > 1440))
            throw new ArgumentException("This overnight shift extends past the supported date range.");
        var baseDate = workDate.ToDateTime(TimeOnly.MinValue);
        DateTimeOffset Convert(int minute)
        {
            var local = baseDate.AddMinutes(minute);
            if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
                throw new ArgumentException($"Local time {local:yyyy-MM-dd HH:mm} is ambiguous or nonexistent in {zone.Id}.");
            return new DateTimeOffset(local, zone.GetUtcOffset(local));
        }
        var resolvedSegments = segments.Select(segment => new ShiftInterval(Convert(segment.Start), Convert(segment.End))).ToArray();
        var interval = new ShiftInterval(resolvedSegments[0].Start, resolvedSegments[^1].End);
        var elapsed = (interval.End - interval.Start).TotalMinutes;
        if (elapsed is <= 0 or >= 1440)
            throw new ArgumentException("The dated shift must last more than zero and less than 24 elapsed hours.");
        var resolvedBreaks = new List<ResolvedBreak>();
        foreach (var item in Breaks.OrderBy(item => item.StartMinute))
        {
            resolvedBreaks.Add(new ResolvedBreak(new ShiftInterval(
                Convert(StartMinuteOfDay + item.StartMinute), Convert(StartMinuteOfDay + item.EndMinute)), item.IsPaid));
        }
        for (var index = 1; index < segments.Length; index++)
        {
            if (segments[index].Start > segments[index - 1].End)
                resolvedBreaks.Add(new ResolvedBreak(new ShiftInterval(
                    Convert(segments[index - 1].End), Convert(segments[index].Start)), false, true));
        }
        var ordered = resolvedBreaks.OrderBy(item => item.Interval.Start).ToArray();
        var unpaid = ordered.Where(item => !item.IsPaid).Select(item => item.Interval).ToArray();
        var expected = elapsed - unpaid.Sum(item => (item.End - item.Start).TotalMinutes);
        if (SchedulingMode != SchedulingMode.Fixed && RequiredNetMinutes is int required) expected = required;
        var grace = new GracePeriodPreview(GracePeriodEnabled, GracePeriodMinutes, StartFromGrace,
            PreCaptureMinutes, PostCaptureMinutes, interval.Start.AddMinutes(-PreCaptureMinutes),
            interval.End.AddMinutes(PostCaptureMinutes),
            GracePeriodEnabled && StartFromGrace ? interval.Start.AddMinutes(GracePeriodMinutes) : null);
        ResolvedFlexibleWindow? flexible = null;
        if (SchedulingMode != SchedulingMode.Fixed && RequiredNetMinutes is int net &&
            EarliestTimeIn is TimeOnly earliest && LatestTimeIn is TimeOnly latestIn && LatestTimeOut is TimeOnly latestOut)
        {
            flexible = new(Convert(MinuteOf(earliest)), Convert(MinuteOf(latestIn)), Convert(MinuteOf(latestOut)),
                CoreStart is TimeOnly coreStart ? Convert(MinuteOf(coreStart)) : null,
                CoreEnd is TimeOnly coreEnd ? Convert(MinuteOf(coreEnd)) : null, net, BreakRule);
        }
        return new(workDate, zone.Id, interval, unpaid, (int)expected, ordered, SchedulingMode, grace, flexible);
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

public sealed class ShiftSegment(Guid companyId, Guid shiftDefinitionId, int startMinute, int endMinute)
{
    public Guid CompanyId { get; private init; } = companyId;
    public Guid ShiftDefinitionId { get; private init; } = shiftDefinitionId;
    public int StartMinute { get; private init; } = startMinute;
    public int EndMinute { get; private init; } = endMinute;
}
