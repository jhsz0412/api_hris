namespace EmployeeRelations.Domain;

public enum DisciplinaryActionStatus
{
    Draft = 0,
    PendingExecution = 1,
    Scheduled = 2,
    Executed = 3,
    Failed = 4,
    Cancelled = 5
}

public sealed class DisciplinaryAction
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string ActionNumber { get; set; } = string.Empty;
    public Guid CaseId { get; set; }
    public Guid DecisionId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid ActionTypeId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateOnly EffectiveDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public DisciplinaryActionStatus Status { get; set; } = DisciplinaryActionStatus.Draft;
    public string? ExecutionNotes { get; set; }
    public DateTime? ExecutedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<DisciplinaryActionHistory> History { get; private set; } = [];

    public void Validate()
    {
        ActionNumber = ActionNumber?.Trim() ?? string.Empty;
        Reason = Reason?.Trim() ?? string.Empty;
        ExecutionNotes = string.IsNullOrWhiteSpace(ExecutionNotes) ? null : ExecutionNotes.Trim();
        if (string.IsNullOrWhiteSpace(ActionNumber) || ActionNumber.Length > 50)
            throw new ArgumentException("Action number is required.");
        if (string.IsNullOrWhiteSpace(Reason) || Reason.Length > 4000)
            throw new ArgumentException("Action reason is required.");
        if (EndDate.HasValue && EndDate.Value < EffectiveDate)
            throw new ArgumentException("Action end date cannot be before effective date.");
    }
}

public sealed class DisciplinaryActionHistory
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ActionId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
