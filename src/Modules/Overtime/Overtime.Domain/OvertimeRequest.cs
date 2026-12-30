using System.Text.Json;

namespace Overtime.Domain;

public enum OvertimeRequestState { Draft, Submitted, UnderApproval, Returned, Approved, Rejected, Withdrawn, Cancelled }
public enum OvertimeWorkClass { MissingSchedule, WorkingDay, RestDay, Holiday }
public sealed record OvertimeWindow(DateTimeOffset Start, DateTimeOffset End)
{
    public bool Overlaps(OvertimeWindow other) => Start < other.End && other.Start < End;
}
public sealed record OvertimeSegment(DateOnly Date, DateTimeOffset Start, DateTimeOffset End, int Minutes,
    OvertimeWorkClass Classification, string? CalendarRevision);
public sealed record OvertimeScheduleDay(DateOnly Date, bool Published, OvertimeWorkClass Classification,
    Guid? RevisionId, string? CalendarRevision, string? Shift, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt,
    string? Holiday, OvertimeWindow[] WorkingIntervals);
public sealed record OvertimeEmployment(Guid EmployeeId, string EmployeeNumber, string Name, Guid DepartmentId,
    Guid PositionId, Guid TypeId, Guid StatusId, bool Eligible);
public sealed record OvertimeEvidence(Guid DocumentId, Guid VersionId);
public sealed record OvertimePlan(OvertimeEmployment Employment, string TimeZone, Guid? PolicyId, string? PolicyName,
    OvertimeRules? PolicyRules, OvertimeWindow Window, int UnpaidBreakMinutes, int RequestedMinutes,
    bool PreferCto, OvertimeSegment[] Segments, OvertimeScheduleDay[] Schedule);

public sealed class OvertimeRequest
{
    private OvertimeRequest() { }

    public Guid Id { get; private init; }
    public Guid CompanyId { get; private init; }
    public Guid EmployeeId { get; private init; }
    public Guid AuthorUserId { get; private init; }
    public DateOnly WorkDate { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public OvertimeRequestState State { get; private set; }
    public int Version { get; private set; }
    public string SnapshotJson { get; private set; } = "";
    public string? Reason { get; private set; }
    public string? ExceptionReason { get; private set; }
    public string EvidenceJson { get; private set; } = "[]";
    public string ExceptionsJson { get; private set; } = "[]";
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    public OvertimePlan Plan() => JsonSerializer.Deserialize<OvertimePlan>(SnapshotJson)!;
    public OvertimeEvidence[] Evidence() => JsonSerializer.Deserialize<OvertimeEvidence[]>(EvidenceJson) ?? [];
    public string[] Exceptions() => JsonSerializer.Deserialize<string[]>(ExceptionsJson) ?? [];

    public static OvertimeRequest Create(Guid company, Guid id, Guid employee, Guid author) =>
        new() { CompanyId = company, Id = id, EmployeeId = employee, AuthorUserId = author };

    public void SaveDraft(DateOnly date, OvertimePlan plan, string? reason, string? exceptionReason, OvertimeEvidence[] evidence)
    {
        if (State is not (OvertimeRequestState.Draft or OvertimeRequestState.Returned))
            throw new InvalidOperationException("Only draft or returned overtime requests can be edited.");
        SetPlan(date, plan);
        Reason = reason;
        ExceptionReason = exceptionReason;
        EvidenceJson = JsonSerializer.Serialize(evidence);
        Version++;
    }

    public void Submit(OvertimePlan plan, string[] exceptions)
    {
        if (State is not (OvertimeRequestState.Draft or OvertimeRequestState.Returned))
            throw new InvalidOperationException("Only draft or returned overtime requests can be submitted.");
        SetPlan(WorkDate, plan);
        ExceptionsJson = JsonSerializer.Serialize(exceptions);
        State = OvertimeRequestState.Submitted;
        Version++;
    }

    public void Withdraw()
    {
        if (State is not (OvertimeRequestState.Draft or OvertimeRequestState.Returned or OvertimeRequestState.Submitted))
            throw new InvalidOperationException("This overtime request is no longer available to withdraw.");
        State = OvertimeRequestState.Withdrawn;
        Version++;
    }

    private void SetPlan(DateOnly date, OvertimePlan plan)
    {
        WorkDate = date;
        StartsAt = plan.Window.Start;
        EndsAt = plan.Window.End;
        SnapshotJson = JsonSerializer.Serialize(plan);
    }
}

public sealed class OvertimeRequestEvent
{
    public Guid CompanyId { get; init; }
    public Guid RequestId { get; init; }
    public Guid OperationId { get; init; }
    public int Version { get; init; }
    public Guid ActorUserId { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public string Action { get; init; } = "";
    public string InputFingerprint { get; init; } = "";
    public OvertimeRequestState State { get; init; }
}
