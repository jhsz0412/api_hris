using System.Text.Json;

namespace Scheduling.Domain;

public enum ScheduleApprovalStatus { Draft = 1, SubmissionPending, Pending, Approved, Rejected, Cancelled, DirectOverride }
public enum ScheduleApplicationStatus { NotApplied = 1, Applied, Conflict, Dismissed }
public sealed record ScheduleChangeLine(DateOnly WorkDate, Guid OriginalRevisionId, Guid? ShiftRevisionId, string? Remarks = null);
public sealed record ScheduleChangeEvidence(Guid DocumentId, Guid VersionId, string Name);

public sealed class ScheduleChangeApplication
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public Guid EmployeeId { get; init; }
    public Guid AuthorUserId { get; init; }
    public DateOnly WorkDate { get; private set; }
    public Guid OriginalRevisionId { get; private set; }
    public Guid? ProposedShiftRevisionId { get; private set; }
    public bool HolidayWorkAuthorized { get; private set; }
    public string Reason { get; private set; } = "";
    public ScheduleApprovalStatus ApprovalStatus { get; private set; } = ScheduleApprovalStatus.Draft;
    public ScheduleApplicationStatus ApplicationStatus { get; private set; } = ScheduleApplicationStatus.NotApplied;
    public string? Conflict { get; private set; }
    public Guid? SubmissionKey { get; private set; }
    public Guid? ApprovalRequestId { get; private set; }
    public Guid? SubmittedByUserId { get; private set; }
    public Guid? SubmittedByEmployeeId { get; private set; }
    public Guid? LeaseToken { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }
    public Guid? AppliedRevisionId { get; private set; }
    public string? LinesJson { get; private set; }
    public string? EvidenceJson { get; private set; }
    public string? AppliedRevisionsJson { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    public void Draft(DateOnly date, Guid original, Guid? shift, string reason, bool holidayWork)
    {
        RequireDraft();
        WorkDate = date;
        OriginalRevisionId = original;
        ProposedShiftRevisionId = shift;
        Reason = ReasonText(reason);
        HolidayWorkAuthorized = holidayWork;
        Conflict = null;
    }

    public void Draft(ScheduleChangeLine[] lines, string reason, bool holidayWork, ScheduleChangeEvidence[] evidence)
    {
        var first = lines[0];
        Draft(first.WorkDate, first.OriginalRevisionId, first.ShiftRevisionId, reason, holidayWork);
        LinesJson = JsonSerializer.Serialize(lines);
        EvidenceJson = evidence.Length == 0 ? null : JsonSerializer.Serialize(evidence);
    }

    public ScheduleChangeLine[] Lines() => LinesJson is null
        ? [new(WorkDate, OriginalRevisionId, ProposedShiftRevisionId)]
        : JsonSerializer.Deserialize<ScheduleChangeLine[]>(LinesJson)!;

    public ScheduleChangeEvidence[] Evidence() => EvidenceJson is null ? [] : JsonSerializer.Deserialize<ScheduleChangeEvidence[]>(EvidenceJson)!;

    public void RecordAppliedRevisions(Guid[] applied) => AppliedRevisionsJson = JsonSerializer.Serialize(applied);

    public void RequireDraft()
    {
        if (ApprovalStatus != ScheduleApprovalStatus.Draft)
            throw new InvalidOperationException("Only a draft can be edited.");
    }

    public void Submit(Guid actorUser, Guid? actorEmployee, DateTime now)
    {
        RequireDraft();
        ApprovalStatus = ScheduleApprovalStatus.SubmissionPending;
        Conflict = null;
        SubmissionKey = Guid.NewGuid();
        SubmittedByUserId = actorUser;
        SubmittedByEmployeeId = actorEmployee;
        NextAttemptAtUtc = now;
    }

    public Guid Lease(DateTime now)
    {
        var token = Guid.NewGuid();
        LeaseToken = token;
        NextAttemptAtUtc = now.AddMinutes(2);
        return token;
    }

    public void Retry(DateTime now)
    {
        LeaseToken = null;
        NextAttemptAtUtc = now.AddSeconds(30);
    }

    public void RoutingFailed(string reason)
    {
        ApprovalStatus = ScheduleApprovalStatus.Draft;
        Conflict = reason;
        SubmissionKey = LeaseToken = null;
        NextAttemptAtUtc = null;
    }

    public void RecordRequest(Guid request)
    {
        if (ApprovalRequestId.HasValue && ApprovalRequestId != request)
            throw new InvalidOperationException("The approval request does not match this schedule change.");
        ApprovalRequestId = request;
        LeaseToken = null;
        NextAttemptAtUtc = null;
        if (ApprovalStatus == ScheduleApprovalStatus.SubmissionPending) ApprovalStatus = ScheduleApprovalStatus.Pending;
    }

    public void Complete(ScheduleApprovalStatus approval, Guid? revision, string? conflict)
    {
        ApprovalStatus = approval;
        AppliedRevisionId = revision;
        Conflict = conflict;
        ApplicationStatus = revision.HasValue ? ScheduleApplicationStatus.Applied
            : conflict is null ? ScheduleApplicationStatus.NotApplied : ScheduleApplicationStatus.Conflict;
    }

    public void Dismiss()
    {
        if (ApplicationStatus != ScheduleApplicationStatus.Conflict)
            throw new InvalidOperationException("Only an application conflict can be dismissed.");
        ApplicationStatus = ScheduleApplicationStatus.Dismissed;
    }

    public static string ReasonText(string? reason)
    {
        var text = reason?.Trim() ?? "";
        return text.Length is > 0 and <= 500 ? text : throw new ArgumentException("Enter a reason of up to 500 characters.");
    }
}

public sealed record ScheduleChangeEvent(Guid CompanyId, Guid ApplicationId, string Event,
    DateTime OccurredAtUtc, Guid? ActorUserId, string? Details)
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

public sealed record ScheduleChangeReceipt(Guid CompanyId, Guid EventId, Guid ApplicationId, Guid SubmissionKey, Guid RequestId);
