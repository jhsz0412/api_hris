namespace Scheduling.Domain;

public enum ScheduleAssignmentType { Range = 1, Template = 2 }

public sealed class EmployeeScheduleAssignment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public Guid EmployeeId { get; init; }
    public Guid PatternVersionId { get; private set; }
    public DateOnly CycleAnchorDate { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? FirstEffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public string Name { get; private set; } = "";
    public ScheduleAssignmentType AssignmentType { get; private set; } = ScheduleAssignmentType.Template;
    public Guid? ShiftRevisionId { get; private set; }
    public string? WorkingDays { get; private set; }
    public int? RotationStartPosition { get; private set; }
    public string? Remarks { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    public void Set(Guid patternVersionId, DateOnly anchor, DateOnly from, DateOnly? to,
        string? name = null, ScheduleAssignmentType assignmentType = ScheduleAssignmentType.Template,
        Guid? shiftRevisionId = null, IEnumerable<int>? workingDays = null, int? rotationStartPosition = null,
        string? remarks = null)
    {
        if (patternVersionId == Guid.Empty || anchor == default || from == default || to < from)
            throw new ArgumentException("Select a pattern, a cycle anchor and a valid effective date range.");
        if (!Enum.IsDefined(assignmentType))
            throw new ArgumentException("Select a valid assignment type.");
        var normalizedName = name?.Trim() ?? "";
        if (normalizedName.Length > 150) throw new ArgumentException("Enter an assignment name of up to 150 characters.");
        var normalizedRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        if (normalizedRemarks?.Length > 1000) throw new ArgumentException("Enter remarks of up to 1000 characters.");
        string? workingDayList = null;
        if (assignmentType == ScheduleAssignmentType.Range)
        {
            if (shiftRevisionId is not Guid shift || shift == Guid.Empty)
                throw new ArgumentException("Range assignments require a work shift.");
            if (workingDays is null) throw new ArgumentException("Range assignments require working-day rules.");
            var ordered = workingDays.Distinct().OrderBy(day => day).ToArray();
            if (ordered.Length == 0 || ordered.Any(day => day is < 1 or > 7))
                throw new ArgumentException("Working days must select at least one day from Monday to Sunday.");
            workingDayList = string.Join(',', ordered);
            rotationStartPosition = null;
        }
        else
        {
            if (shiftRevisionId.HasValue && shiftRevisionId != Guid.Empty)
                throw new ArgumentException("Template assignments use a work schedule template, not a work shift.");
            shiftRevisionId = null;
            if (workingDays is not null && workingDays.Any())
                throw new ArgumentException("Working-day rules apply only to Range assignments.");
            if (rotationStartPosition is < 1 or > 56)
                throw new ArgumentException("Select a rotation start position from cycle day 1 to 56.");
        }
        PatternVersionId = patternVersionId;
        CycleAnchorDate = anchor;
        EffectiveFrom = from;
        if (FirstEffectiveFrom == null || from < FirstEffectiveFrom) FirstEffectiveFrom = from;
        EffectiveTo = to;
        Name = normalizedName;
        AssignmentType = assignmentType;
        ShiftRevisionId = shiftRevisionId;
        WorkingDays = workingDayList;
        RotationStartPosition = rotationStartPosition;
        Remarks = normalizedRemarks;
    }

    public void TrimEnd(DateOnly to)
    {
        if (to < EffectiveFrom) throw new ArgumentException("An assignment cannot end before it starts.");
        if (EffectiveTo is not null && EffectiveTo <= to) return;
        EffectiveTo = to;
    }

    public bool Covers(DateOnly date) => EffectiveFrom <= date && (EffectiveTo == null || date <= EffectiveTo);
}

public enum ScheduleDayStatus { Missing = 0, Working = 1, Rest = 2, Holiday = 3 }

public sealed class EmployeeScheduleDay
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public Guid EmployeeId { get; init; }
    public DateOnly WorkDate { get; init; }
    public Guid PatternVersionId { get; init; }
    public Guid? ShiftRevisionId { get; init; }
    public string? ShiftName { get; init; }
    public int Revision { get; init; } = 1;
    public bool IsCurrent { get; private set; } = true;
    public bool HolidayWorkAuthorized { get; init; }
    public string TimeZoneId { get; init; } = "";
    public DateTimeOffset? StartsAt { get; init; }
    public DateTimeOffset? EndsAt { get; init; }
    public int ExpectedMinutes { get; init; }
    public string BreaksJson { get; init; } = "[]";
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }

    public ScheduleDayStatus Status => StartsAt.HasValue ? ScheduleDayStatus.Working : ScheduleDayStatus.Rest;
    public void Retire() => IsCurrent = false;
}

public sealed class SchedulingOperation
{
    public Guid CompanyId { get; init; }
    public Guid OperationId { get; init; }
    public string Kind { get; init; } = "";
    public string Fingerprint { get; init; } = "";
    public string ResultJson { get; init; } = "";
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; set; }
}
