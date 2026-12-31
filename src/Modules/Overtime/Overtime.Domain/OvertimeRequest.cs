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
public sealed record OvertimeShiftOverrides(
    int? MaximumApplicationMinutes = null, int? MaximumUnpaidBreakMinutes = null,
    int? MaximumDailyMinutes = null, int? MinimumDailyMinutes = null, int? MinimumApplicationMinutes = null,
    bool? AllowBeforeShift = null, bool? AllowAfterShift = null,
    int? AutoBreakThresholdMinutes = null, int? AutoBreakDeductionMinutes = null);
public sealed record OvertimeShiftProfile(
    string? Code = null, string? ShiftType = null, string? SchedulingMode = null, int? ShiftVersion = null,
    bool IsOvernight = false, DateTimeOffset? FlexibleEarliestTimeIn = null,
    DateTimeOffset? FlexibleLatestTimeIn = null, DateTimeOffset? FlexibleLatestTimeOut = null,
    DateTimeOffset? CoreStart = null, DateTimeOffset? CoreEnd = null, int? RequiredNetMinutes = null,
    string? FlexibleBreakRule = null, bool GracePeriodEnabled = false, int GracePeriodMinutes = 0,
    bool StartFromGrace = false, int PreCaptureMinutes = 0, int PostCaptureMinutes = 0);
public sealed record OvertimeScheduleDay(DateOnly Date, bool Published, OvertimeWorkClass Classification,
    Guid? RevisionId, string? CalendarRevision, string? Shift, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt,
    string? Holiday, OvertimeWindow[] WorkingIntervals, OvertimeShiftOverrides? ShiftOvertime = null,
    OvertimeShiftProfile? ShiftProfile = null);
public sealed record OvertimeEmployment(Guid EmployeeId, string EmployeeNumber, string Name, Guid DepartmentId,
    Guid PositionId, Guid TypeId, Guid StatusId, bool Eligible, Guid PersonId = default);
public sealed record OvertimeEvidence(Guid DocumentId, Guid VersionId);
public sealed record OvertimeAuthorization(OvertimeWindow Window, int UnpaidBreakMinutes, int Minutes);
public sealed record OvertimePlan(OvertimeEmployment Employment, string TimeZone, Guid? PolicyId, string? PolicyName,
    OvertimeRules? PolicyRules, OvertimeWindow Window, int UnpaidBreakMinutes, int RequestedMinutes,
    bool PreferCto, OvertimeSegment[] Segments, OvertimeScheduleDay[] Schedule,
    OvertimeShiftOverrides? ShiftOvertime = null, OvertimeShiftProfile? ShiftProfile = null);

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
    public Guid? SubmissionKey { get; private set; }
    public Guid? SubmittedByUserId { get; private set; }
    public Guid? ApprovalRequestId { get; private set; }
    public OvertimeRequestState? ReviewTarget { get; private set; }
    public string? ReviewReason { get; private set; }
    public Guid? ReviewActorId { get; private set; }
    public string? AuthorizationJson { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    public OvertimePlan Plan() => JsonSerializer.Deserialize<OvertimePlan>(SnapshotJson)!;
    public OvertimeEvidence[] Evidence() => JsonSerializer.Deserialize<OvertimeEvidence[]>(EvidenceJson) ?? [];
    public string[] Exceptions() => JsonSerializer.Deserialize<string[]>(ExceptionsJson) ?? [];
    public OvertimeAuthorization? Authorization() => AuthorizationJson is null ? null :
        JsonSerializer.Deserialize<OvertimeAuthorization>(AuthorizationJson);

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

    public void Submit(OvertimePlan plan, string[] exceptions, Guid submissionKey, Guid actor)
    {
        if (State is not (OvertimeRequestState.Draft or OvertimeRequestState.Returned))
            throw new InvalidOperationException("Only draft or returned overtime requests can be submitted.");
        SetPlan(WorkDate, plan);
        ExceptionsJson = JsonSerializer.Serialize(exceptions);
        SubmissionKey = submissionKey;
        SubmittedByUserId = actor;
        ApprovalRequestId = null;
        ReviewTarget = null;
        ReviewReason = null;
        ReviewActorId = null;
        AuthorizationJson = null;
        State = OvertimeRequestState.Submitted;
        Version++;
    }

    public void Withdraw()
    {
        if (State is not (OvertimeRequestState.Draft or OvertimeRequestState.Returned))
            throw new InvalidOperationException("This overtime request is no longer available to withdraw.");
        State = OvertimeRequestState.Withdrawn;
        Version++;
    }

    public void AttachApproval(Guid approval)
    {
        RequirePendingReview();
        if (approval == Guid.Empty || ApprovalRequestId is Guid id && id != approval)
            throw new InvalidOperationException("Approval does not match the overtime submission.");
        ApprovalRequestId = approval;
        State = OvertimeRequestState.UnderApproval;
        Version++;
    }

    public void ProposePartial(OvertimeWindow interval, int breakMinutes, string reason, Guid actor)
    {
        RequirePendingReview();
        var plan = Plan();
        if (plan.PolicyRules?.AllowPartialApproval != true || ReviewTarget.HasValue)
            throw new InvalidOperationException("Partial approval is unavailable for this request.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(plan.TimeZone);
        if (interval.Start < plan.Window.Start || interval.End > plan.Window.End || breakMinutes > plan.UnpaidBreakMinutes)
            throw new ArgumentException("The approved interval and break must fit the request.");
        var minutes = OvertimeDuration.Split(interval, breakMinutes, zone, plan.PolicyRules, new Dictionary<DateOnly, OvertimeScheduleDay>())
            .Sum(x => x.Minutes);
        if (minutes <= 0 || minutes >= plan.RequestedMinutes)
            throw new ArgumentException("Partial approval must be positive and shorter than requested overtime.");
        AuthorizationJson = JsonSerializer.Serialize(new OvertimeAuthorization(interval, breakMinutes, minutes));
        ReviewReason = reason;
        ReviewActorId = actor;
        Version++;
    }

    public void RequestReviewOutcome(OvertimeRequestState target, string? reason, Guid actor)
    {
        if (State == OvertimeRequestState.Approved && target == OvertimeRequestState.Cancelled)
        {
            State = OvertimeRequestState.Cancelled;
            ReviewReason = reason;
            ReviewActorId = actor;
            Version++;
            return;
        }
        RequirePendingReview();
        if (ReviewTarget.HasValue || target is not (OvertimeRequestState.Returned or OvertimeRequestState.Cancelled or OvertimeRequestState.Withdrawn))
            throw new InvalidOperationException("The request already has a pending review action.");
        ReviewTarget = target;
        ReviewReason = reason;
        ReviewActorId = actor;
        Version++;
    }

    public void ApplyApproval(OvertimeRequestState result, Guid? approvalId, string? reason = null)
    {
        RequirePendingReview();
        if (ApprovalRequestId.HasValue && ApprovalRequestId != approvalId)
            throw new InvalidOperationException("Approval does not match the overtime submission.");
        if (result is not (OvertimeRequestState.Approved or OvertimeRequestState.Rejected or OvertimeRequestState.Cancelled or
            OvertimeRequestState.Returned or OvertimeRequestState.Withdrawn))
            throw new ArgumentException("Unsupported overtime approval outcome.");
        ApprovalRequestId = approvalId;
        if (result == OvertimeRequestState.Approved)
        {
            if (Plan().PolicyRules?.RequiresApproval != false && !approvalId.HasValue)
                throw new InvalidOperationException("The policy requires a centralized approval outcome.");
            var plan = Plan();
            AuthorizationJson ??= JsonSerializer.Serialize(new OvertimeAuthorization(plan.Window, plan.UnpaidBreakMinutes, plan.RequestedMinutes));
        }
        else AuthorizationJson = null;
        if (reason is not null) ReviewReason = reason;
        ReviewTarget = null;
        State = result;
        Version++;
    }

    private void RequirePendingReview()
    {
        if (State is not (OvertimeRequestState.Submitted or OvertimeRequestState.UnderApproval))
            throw new InvalidOperationException("The request is no longer awaiting review.");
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
    public Guid? ApprovalRequestId { get; init; }
    public string? ReviewSnapshotJson { get; init; }
    public OvertimeRequestState State { get; init; }
}
