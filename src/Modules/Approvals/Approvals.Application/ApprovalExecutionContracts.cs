using Approvals.Domain;

namespace Approvals.Application;

public sealed record ApprovalSubmission(Guid CompanyId, string ApplicationTypeCode, Guid SourceRecordId,
    Guid ApplicantEmployeeId, Guid SubmissionKey, Guid? CorrelationId = null);

public sealed record ApprovalSourceRecord(Guid CompanyId, Guid SourceRecordId, Guid ApplicantEmployeeId,
    bool CanSubmit, Guid? ActorUserId = null, Guid? ActorEmployeeId = null, bool CanCancel = false,
    bool RequireIndependentApproval = false);

/// <summary>The owning module authorizes the caller and verifies its source record. This lookup must be read-only.</summary>
public interface IApprovalSubmissionSource
{
    string ApplicationTypeCode { get; }
    // Keep returning an authorized source for retries even after the source stops accepting new submissions.
    Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct);
}

public sealed record ApprovalExecutionActor(ApprovalActor Actor, bool CanDecide, bool CanCancelOwn, bool CanCancelAny);

public interface IApprovalExecutionAccess
{
    ApprovalExecutionActor RequireCompany(bool write);
}

public sealed record ApprovalRequestReceipt(Guid RequestId, Guid WorkflowRevisionId, int WorkflowVersion, ApprovalRequestStatus Status);
public sealed record ApprovalSubmissionResult(ApprovalRequestReceipt Request, bool IsReplay);
public sealed record ApprovalDecisionResult(ApprovalRequestReceipt Request, Guid TaskId, ApprovalTaskStatus TaskStatus, bool IsReplay);
public sealed record ApprovalTaskState(Guid TaskId, Guid ApproverEmployeeId, ApprovalTaskStatus Status, bool IsUnavailable);
public sealed record ApprovalLevelState(int LevelNumber, string Name, ApprovalCompletionRule CompletionRule,
    ApprovalLevelStatus Status, bool IsBlocked, ApprovalTaskState[] Tasks);
public sealed record ApprovalExecutionState(ApprovalRequestReceipt Request, ApprovalMode ApprovalMode, DateTime SubmittedAtUtc,
    DateTime? CompletedAtUtc, bool IsBlocked, ApprovalLevelState[] Levels);

public interface IApprovalExecutionRepository
{
    Task<T> SubmitAsync<T>(Guid companyId, Guid applicationTypeId, Guid sourceRecordId, Guid submissionKey,
        Func<Task<T>> command, CancellationToken ct);
    Task<T> ChangeRequestAsync<T>(Guid companyId, Guid requestId, Func<Task<T>> command, CancellationToken ct);
    Task<ApprovalRequest?> FindSubmissionAsync(Guid companyId, Guid submissionKey, CancellationToken ct);
    Task<bool> HasPendingOrApprovedSourceAsync(Guid companyId, Guid applicationTypeId, Guid sourceRecordId, CancellationToken ct);
    Task<ApprovalRequest?> GetRequestAsync(Guid companyId, Guid requestId, bool track, CancellationToken ct);
    Task<ApprovalOutboxMessage?> GetOutcomeAsync(Guid companyId, Guid requestId, CancellationToken ct);
    void Add(ApprovalRequest request);
    void Add(ApprovalAuditEvent auditEvent);
    void Add(ApprovalOutboxMessage message);
}
