using System.Text.Json;

namespace Approvals.Domain;

public sealed class ApprovalAuditEvent : ICompanyApprovalRecord
{
    private ApprovalAuditEvent() { }

    public ApprovalAuditEvent(Guid companyId, ApprovalEventType eventType, Guid correlationId, DateTime occurredAtUtc,
        Guid? workflowId = null, Guid? requestId = null, Guid? taskId = null, Guid? actorUserId = null,
        Guid? actorEmployeeId = null, int? levelNumber = null)
    {
        ApprovalRules.Defined(eventType);
        CompanyId = ApprovalRules.Id(companyId, nameof(companyId));
        CorrelationId = ApprovalRules.Id(correlationId, nameof(correlationId));
        OccurredAtUtc = ApprovalRules.Utc(occurredAtUtc);
        EventType = eventType;
        WorkflowId = workflowId;
        RequestId = requestId;
        TaskId = taskId;
        ActorUserId = actorUserId;
        ActorEmployeeId = actorEmployeeId;
        if (levelNumber < 1) throw new ArgumentOutOfRangeException(nameof(levelNumber));
        LevelNumber = levelNumber;
    }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid? WorkflowId { get; private init; }
    public Guid? RequestId { get; private init; }
    public Guid? TaskId { get; private init; }
    public ApprovalEventType EventType { get; private init; }
    public Guid? ActorUserId { get; private init; }
    public Guid? ActorEmployeeId { get; private init; }
    public DateTime OccurredAtUtc { get; private init; }
    public Guid CorrelationId { get; private init; }
    public int? LevelNumber { get; private init; }
}

public sealed class ApprovalOutboxMessage : ICompanyApprovalRecord
{
    private ApprovalOutboxMessage() { }

    public static ApprovalOutboxMessage FromOutcome(ApprovalRequest request)
    {
        if (request.CompletedAtUtc is not DateTime completedAtUtc)
            throw new InvalidOperationException("Only a completed request has an approval outcome.");
        var outcome = request.Status switch
        {
            ApprovalRequestStatus.Approved => ApprovalEventType.RequestApproved,
            ApprovalRequestStatus.Rejected => ApprovalEventType.RequestRejected,
            ApprovalRequestStatus.Cancelled => ApprovalEventType.RequestCancelled,
            _ => throw new InvalidOperationException("Only a completed request has an approval outcome.")
        };
        return new ApprovalOutboxMessage
        {
            CompanyId = request.CompanyId, RequestId = request.Id, EventType = outcome, OccurredAtUtc = completedAtUtc,
            Payload = JsonSerializer.Serialize(new
            {
                request.CompanyId, RequestId = request.Id, request.ApplicationTypeId, request.SourceRecordId,
                request.SubmissionKey, Status = request.Status.ToString()
            })
        };
    }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid RequestId { get; private init; }
    public ApprovalEventType EventType { get; private init; }
    public string Payload { get; private init; } = null!;
    public DateTime OccurredAtUtc { get; private init; }
    public DateTime? ProcessedAtUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }
    public DateTime? LeaseUntilUtc { get; private set; }
    public Guid? LeaseToken { get; private set; }
}
