namespace Scheduling.Domain;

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
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    public void Set(Guid patternVersionId, DateOnly anchor, DateOnly from, DateOnly? to)
    {
        if (patternVersionId == Guid.Empty || anchor == default || from == default || to < from)
            throw new ArgumentException("Select a pattern, a cycle anchor and a valid effective date range.");
        PatternVersionId = patternVersionId;
        CycleAnchorDate = anchor;
        EffectiveFrom = from;
        if (FirstEffectiveFrom == null || from < FirstEffectiveFrom) FirstEffectiveFrom = from;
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
