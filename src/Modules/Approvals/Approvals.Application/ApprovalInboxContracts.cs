using System.ComponentModel.DataAnnotations;
using Approvals.Domain;

namespace Approvals.Application;

public sealed record ApprovalInboxEmployment(Guid CompanyId, Guid EmployeeId, bool CanDecide);

public interface IApprovalInboxAccess
{
    ApprovalInboxEmployment[] ReadEmployments(bool singleCompany = false);
}

public sealed record ApprovalInboxTask(Guid Id, Guid CompanyId, Guid RequestId, string ApplicationTypeName,
    string WorkflowName, int WorkflowVersion, int LevelNumber, string LevelName, ApprovalTaskStatus Status,
    DateTime SubmittedAtUtc, DateTime? DecisionAtUtc);
public sealed record ApprovalInboxPage(ApprovalInboxTask[] Items, bool HasMore);

public sealed record ApprovalTimelineEntry(Guid Id, string EventType, DateTime OccurredAtUtc, int? LevelNumber);
public sealed record ApprovalInboxOwnTask(Guid Id, ApprovalTaskStatus Status, string? Comment, DateTime? DecisionAtUtc);
public sealed record ApprovalInboxRequest(string ApplicationTypeName, string WorkflowName, Guid SourceRecordId,
    ApprovalEmployeeOption Applicant, ApprovalEmployeeOption[] Approvers, ApprovalExecutionState Progress,
    ApprovalInboxOwnTask[] MyTasks, ApprovalTimelineEntry[] Timeline, bool CanDecide);
public sealed record ApprovalInboxDecision([Required] ApprovalDecision? Decision, [StringLength(1000)] string? Comment);

public sealed record ApprovalInboxMetadata(string ApplicationTypeName, string WorkflowName);

public interface IApprovalInboxRepository
{
    Task<ApprovalInboxPage> ListAsync(ApprovalInboxEmployment[] employments, bool history, int offset, int limit, CancellationToken ct);
    Task<ApprovalInboxMetadata> MetadataAsync(Guid companyId, Guid requestId, CancellationToken ct);
    Task<ApprovalTimelineEntry[]> TimelineAsync(Guid companyId, Guid requestId, CancellationToken ct);
}
