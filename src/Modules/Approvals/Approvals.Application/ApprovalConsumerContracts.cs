namespace Approvals.Application;

/// <summary>Internal boundary for a registered source module. The source module persists its submission intent before calling.</summary>
public interface IApprovalConsumerService
{
    Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission submission, CancellationToken ct);
    Task<ApprovalConsumerStatus?> GetStatusAsync(ApprovalSourceCycle cycle, CancellationToken ct);
    Task<ApprovalConsumerStatus> CancelAsync(ApprovalSourceCycle cycle, CancellationToken ct);
}

public sealed record ApprovalSourceCycle(Guid CompanyId, string ApplicationTypeCode, Guid SourceRecordId,
    Guid ApplicantEmployeeId, Guid SubmissionKey, Guid? CorrelationId = null);

public enum ApprovalDeliveryStatus { NotReady = 1, AwaitingConsumer, Applied, NotRecorded }
public sealed record ApprovalConsumerStatus(ApprovalRequestReceipt Request, DateTime SubmittedAtUtc, DateTime? CompletedAtUtc,
    ApprovalDeliveryStatus DeliveryStatus, DateTime? AppliedAtUtc, ApprovalConsumerLevel[]? Levels = null);

public sealed record ApprovalConsumerLevel(int Number, string Name, string Status, int ApprovedTasks, int TotalTasks);

// A consuming module registers this with its source adapter, outcome handler and recovery worker.
public interface IApprovalConsumerRegistration
{
    string ApplicationTypeCode { get; }
}

public sealed class ApprovalSubmissionRejectedException(string message, Exception? inner = null)
    : InvalidOperationException(message, inner);

public enum ApprovalOutcome { Approved = 1, Rejected, Cancelled }

/// <summary>Version 1 of the outcome envelope. EventId is stable across attempts.</summary>
public sealed record ApprovalOutcomeV1(Guid EventId, Guid CompanyId, string ApplicationTypeCode, Guid SourceRecordId,
    Guid ApplicantEmployeeId, Guid RequestId, Guid SubmissionKey, ApprovalOutcome Outcome, DateTime OccurredAtUtc);

public interface IApprovalOutcomeHandler
{
    string ApplicationTypeCode { get; }

    // Return only after the source update and idempotency receipt have committed together.
    Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct);
}

public sealed record ApprovalDeliveryLease(ApprovalOutcomeV1 Outcome, Guid Token, int AttemptCount);

public interface IApprovalOutcomeStore
{
    Task<Guid[]> DueAsync(string[] typeCodes, DateTime nowUtc, int limit, CancellationToken ct);
    Task<ApprovalDeliveryLease?> TryLeaseAsync(Guid eventId, DateTime nowUtc, DateTime untilUtc, CancellationToken ct);
    Task CompleteAsync(ApprovalDeliveryLease lease, DateTime nowUtc, CancellationToken ct);
    Task RetryAsync(ApprovalDeliveryLease lease, DateTime nextAttemptUtc, CancellationToken ct);
}
