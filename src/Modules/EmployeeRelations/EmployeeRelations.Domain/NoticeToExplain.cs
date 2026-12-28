namespace EmployeeRelations.Domain;

public enum NoticeToExplainStatus
{
    Draft = 0,
    PendingAuthorization = 1,
    Authorized = 2,
    Issued = 3,
    Served = 4,
    Acknowledged = 5,
    Responded = 6,
    ExtensionGranted = 7,
    Overdue = 8,
    Cancelled = 9
}

public sealed class NoticeToExplain
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string NoticeNumber { get; set; } = string.Empty;
    public string NormalizedNoticeNumber { get; private set; } = string.Empty;
    public Guid CaseId { get; set; }
    public Guid RespondentEmployeeId { get; set; }
    public string Allegations { get; set; } = string.Empty;
    public string Instructions { get; set; } = string.Empty;
    public DateOnly IssuanceDate { get; set; }
    public DateOnly? ServiceDate { get; set; }
    public DateOnly ResponseDeadline { get; set; }
    public NoticeToExplainStatus Status { get; set; } = NoticeToExplainStatus.Draft;
    public Guid? ApprovalRequestId { get; set; }
    public Guid? SubmissionKey { get; set; }
    public DateTime? NextSubmissionAttemptUtc { get; set; }
    public int SubmissionAttemptCount { get; set; }
    public string? SubmissionFailure { get; set; }
    public DateTime? IssuedAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<NoticeServiceRecord> ServiceRecords { get; private set; } = [];
    public List<EmployeeExplanation> Explanations { get; private set; } = [];

    public void Validate()
    {
        NoticeNumber = NoticeNumber?.Trim() ?? string.Empty;
        NormalizedNoticeNumber = NoticeNumber.ToUpperInvariant();
        Allegations = Allegations?.Trim() ?? string.Empty;
        Instructions = Instructions?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(NoticeNumber) || NoticeNumber.Length > 50)
            throw new ArgumentException("Notice number is required and must be at most 50 characters.");
        if (string.IsNullOrWhiteSpace(Allegations) || Allegations.Length > 10000)
            throw new ArgumentException("Notice allegations are required.");
        if (string.IsNullOrWhiteSpace(Instructions) || Instructions.Length > 10000)
            throw new ArgumentException("Notice instructions are required.");
        if (ResponseDeadline < (ServiceDate ?? IssuanceDate))
            throw new ArgumentException("Response deadline cannot be before service or issuance.");
    }
}

public sealed class NoticeServiceRecord
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid NoticeId { get; set; }
    public DateOnly ServiceDate { get; set; }
    public string ServiceMethod { get; set; } = string.Empty;
    public string? ServedToName { get; set; }
    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class EmployeeExplanation
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid NoticeId { get; set; }
    public Guid RespondentEmployeeId { get; set; }
    public string ExplanationText { get; set; } = string.Empty;
    public DateTime SubmittedAtUtc { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}
