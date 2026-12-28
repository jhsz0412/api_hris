using System.ComponentModel.DataAnnotations;
using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public static class EmployeeRelationsInvestigationPermissions
{
    public const string InvestigationsRead = "employee-relations.investigations.read";
    public const string InvestigationsManage = "employee-relations.investigations.manage";
    public const string DecisionsRead = "employee-relations.decisions.read";
    public const string DecisionsManage = "employee-relations.decisions.manage";
    public const string DecisionsIssue = "employee-relations.decisions.issue";
}

public sealed record InvestigationInput([Required] Guid CaseId, [Required] Guid InvestigatorEmployeeId,
    [Required] string Scope, string? InterviewNotes, string? Summary, string? Recommendation,
    [Required] DateOnly StartedDate, DateOnly? CompletedDate, byte[]? RowVersion);
public sealed record InvestigationFindingInput([Required] string Allegation, [Required] InvestigationFindingStatus Status,
    string? Rationale, Guid? PolicyOffenseId);
public sealed record InvestigationEvidenceInput([Required] string Title, string? Description, string? StorageKey);
public sealed record InvestigationFindingResponse(Guid Id, Guid? PolicyOffenseId, string Allegation,
    InvestigationFindingStatus Status, string? Rationale);
public sealed record InvestigationEvidenceResponse(Guid Id, string Title, string? Description,
    string? StorageKey, DateTime RecordedAtUtc);
public sealed record InvestigationResponse(Guid Id, Guid CaseId, Guid InvestigatorEmployeeId, string Scope,
    string? InterviewNotes, string? Summary, string? Recommendation, DateOnly StartedDate, DateOnly? CompletedDate,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion,
    InvestigationFindingResponse[] Findings, InvestigationEvidenceResponse[] Evidence);

public sealed record NoticeOfDecisionInput([Required] string DecisionNumber, [Required] Guid CaseId,
    [Required] Guid RespondentEmployeeId, Guid? InvestigationId, [Required] string DecisionText,
    string? OutcomeRemarks, byte[]? RowVersion);
public sealed record NoticeOfDecisionStatusInput([Required] NoticeOfDecisionStatus Status,
    DateOnly? IssuanceDate, DateOnly? ServiceDate, [Required] byte[] RowVersion);
public sealed record DecisionSubmissionInput([Required] byte[] RowVersion);
public sealed record NoticeOfDecisionResponse(Guid Id, string DecisionNumber, Guid CaseId,
    Guid RespondentEmployeeId, Guid? InvestigationId, string DecisionText, string? OutcomeRemarks,
    NoticeOfDecisionStatus Status, Guid? ApprovalRequestId, DateOnly? IssuanceDate, DateOnly? ServiceDate,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion,
    Guid? SubmissionKey, string? SubmissionFailure);

public interface IInvestigationRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);
    Task<InvestigationRecord[]> ListAsync(Guid companyId, Guid? caseId, CancellationToken ct);
    Task<InvestigationRecord?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    void Add(InvestigationRecord item);
    void AddFinding(InvestigationFinding finding);
    void AddEvidence(InvestigationEvidence evidence);
    Task<NoticeOfDecision[]> ListDecisionsAsync(Guid companyId, Guid? caseId, CancellationToken ct);
    Task<NoticeOfDecision?> GetDecisionAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> DecisionNumberExistsAsync(Guid companyId, string normalizedNumber, Guid? exceptId, CancellationToken ct);
    void AddDecision(NoticeOfDecision decision);
}
