namespace EmployeeRelations.Domain;

public enum InvestigationFindingStatus
{
    Substantiated = 0,
    Unsubstantiated = 1,
    Inconclusive = 2
}

public enum NoticeOfDecisionStatus
{
    Draft = 0,
    PendingApproval = 1,
    Approved = 2,
    Issued = 3,
    Served = 4,
    Acknowledged = 5,
    Cancelled = 6
}

public sealed class InvestigationRecord
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CaseId { get; set; }
    public Guid InvestigatorEmployeeId { get; set; }
    public string Scope { get; set; } = string.Empty;
    public string? InterviewNotes { get; set; }
    public string? Summary { get; set; }
    public string? Recommendation { get; set; }
    public DateOnly StartedDate { get; set; }
    public DateOnly? CompletedDate { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<InvestigationFinding> Findings { get; private set; } = [];
    public List<InvestigationEvidence> Evidence { get; private set; } = [];

    public void Validate()
    {
        Scope = Scope?.Trim() ?? string.Empty;
        InterviewNotes = string.IsNullOrWhiteSpace(InterviewNotes) ? null : InterviewNotes.Trim();
        Summary = string.IsNullOrWhiteSpace(Summary) ? null : Summary.Trim();
        Recommendation = string.IsNullOrWhiteSpace(Recommendation) ? null : Recommendation.Trim();
        if (string.IsNullOrWhiteSpace(Scope) || Scope.Length > 10000)
            throw new ArgumentException("Investigation scope is required.");
        if (CompletedDate.HasValue && CompletedDate.Value < StartedDate)
            throw new ArgumentException("Investigation completion date cannot be before the start date.");
    }
}

public sealed class InvestigationFinding
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid InvestigationId { get; set; }
    public Guid? PolicyOffenseId { get; set; }
    public string Allegation { get; set; } = string.Empty;
    public InvestigationFindingStatus Status { get; set; }
    public string? Rationale { get; set; }
}

public sealed class InvestigationEvidence
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid InvestigationId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? StorageKey { get; set; }
    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class NoticeOfDecision
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string DecisionNumber { get; set; } = string.Empty;
    public string NormalizedDecisionNumber { get; private set; } = string.Empty;
    public Guid CaseId { get; set; }
    public Guid RespondentEmployeeId { get; set; }
    public Guid? InvestigationId { get; set; }
    public string DecisionText { get; set; } = string.Empty;
    public string? OutcomeRemarks { get; set; }
    public NoticeOfDecisionStatus Status { get; set; } = NoticeOfDecisionStatus.Draft;
    public Guid? ApprovalRequestId { get; set; }
    public Guid? SubmissionKey { get; set; }
    public DateTime? NextSubmissionAttemptUtc { get; set; }
    public int SubmissionAttemptCount { get; set; }
    public string? SubmissionFailure { get; set; }
    public DateOnly? IssuanceDate { get; set; }
    public DateOnly? ServiceDate { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        DecisionNumber = DecisionNumber?.Trim() ?? string.Empty;
        NormalizedDecisionNumber = DecisionNumber.ToUpperInvariant();
        DecisionText = DecisionText?.Trim() ?? string.Empty;
        OutcomeRemarks = string.IsNullOrWhiteSpace(OutcomeRemarks) ? null : OutcomeRemarks.Trim();
        if (string.IsNullOrWhiteSpace(DecisionNumber) || DecisionNumber.Length > 50)
            throw new ArgumentException("Decision number is required.");
        if (string.IsNullOrWhiteSpace(DecisionText) || DecisionText.Length > 20000)
            throw new ArgumentException("Decision text is required.");
    }
}
