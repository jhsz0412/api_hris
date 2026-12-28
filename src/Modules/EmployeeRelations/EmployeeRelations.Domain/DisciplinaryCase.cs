namespace EmployeeRelations.Domain;

public enum DisciplinaryCaseStatus
{
    Open = 0,
    UnderReview = 1,
    AwaitingExplanation = 2,
    UnderInvestigation = 3,
    PendingDecision = 4,
    Resolved = 5,
    Closed = 6,
    Cancelled = 7
}

public enum DisciplinaryCasePriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Critical = 3
}

public sealed class DisciplinaryCase
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string CaseNumber { get; set; } = string.Empty;
    public string NormalizedCaseNumber { get; private set; } = string.Empty;
    public Guid RespondentEmployeeId { get; set; }
    public Guid? AssignedInvestigatorEmployeeId { get; set; }
    public DisciplinaryCasePriority Priority { get; set; } = DisciplinaryCasePriority.Normal;
    public string Allegations { get; set; } = string.Empty;
    public string? Remarks { get; set; }
    public DisciplinaryCaseStatus Status { get; set; } = DisciplinaryCaseStatus.Open;
    public DateOnly OpenedDate { get; set; }
    public DateOnly? TargetDecisionDate { get; set; }
    public DateOnly? ClosedDate { get; set; }
    public Guid? ClosureReasonId { get; set; }
    public string? ClosureRemarks { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<CaseIncident> Incidents { get; private set; } = [];
    public List<CaseAssignment> Assignments { get; private set; } = [];
    public List<CaseHistory> History { get; private set; } = [];

    public void Validate()
    {
        CaseNumber = CaseNumber?.Trim() ?? string.Empty;
        NormalizedCaseNumber = CaseNumber.ToUpperInvariant();
        Allegations = Allegations?.Trim() ?? string.Empty;
        Remarks = string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim();
        ClosureRemarks = string.IsNullOrWhiteSpace(ClosureRemarks) ? null : ClosureRemarks.Trim();
        if (string.IsNullOrWhiteSpace(CaseNumber) || CaseNumber.Length > 50)
            throw new ArgumentException("Case number is required and must be at most 50 characters.");
        if (RespondentEmployeeId == Guid.Empty) throw new ArgumentException("Respondent employee is required.");
        if (string.IsNullOrWhiteSpace(Allegations) || Allegations.Length > 10000)
            throw new ArgumentException("Allegations are required and must be at most 10000 characters.");
        if (TargetDecisionDate.HasValue && TargetDecisionDate.Value < OpenedDate)
            throw new ArgumentException("Target decision date cannot be before the case opened date.");
        if (ClosedDate.HasValue && ClosedDate.Value < OpenedDate)
            throw new ArgumentException("Closed date cannot be before the case opened date.");
    }
}

public sealed class CaseIncident
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CaseId { get; set; }
    public Guid IncidentReportId { get; set; }
    public DateTime LinkedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class CaseAssignment
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CaseId { get; set; }
    public Guid InvestigatorEmployeeId { get; set; }
    public DateOnly AssignedDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Remarks { get; set; }
}

public sealed class CaseHistory
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CaseId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public Guid? ActorUserId { get; set; }
    public Guid? ActorEmployeeId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
