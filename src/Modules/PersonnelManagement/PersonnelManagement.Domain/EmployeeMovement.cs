using System.Text.RegularExpressions;

namespace PersonnelManagement.Domain;

public enum EmployeeMovementStatus
{
    Draft = 0,
    PendingApproval = 1,
    Approved = 2,
    Scheduled = 3,
    Executing = 4,
    Completed = 5,
    ExecutionFailed = 6,
    Rejected = 7,
    Cancelled = 8
}

public sealed class EmployeeMovement
{
    private static readonly Regex NumberPattern = new(@"\A[A-Za-z0-9][A-Za-z0-9._-]*\z", RegexOptions.Compiled);

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid TargetCompanyId { get; set; }
    public string MovementNumber { get; set; } = string.Empty;
    public string NormalizedMovementNumber { get; private set; } = string.Empty;
    public Guid EmployeeId { get; set; }
    public Guid PersonId { get; set; }
    public Guid MovementTypeId { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Reason { get; set; }
    public string? Remarks { get; set; }
    public EmployeeMovementStatus Status { get; private set; } = EmployeeMovementStatus.Draft;
    public bool IsCrossCompany => CompanyId != TargetCompanyId;
    public int Version { get; private set; } = 1;

    public Guid? SubmissionKey { get; private set; }
    public Guid? SubmittedByUserId { get; private set; }
    public DateTime? SubmittedAtUtc { get; private set; }
    public Guid? ApprovalRequestId { get; private set; }
    public DateTime? ApprovedAtUtc { get; private set; }
    public DateOnly? ExecutedDate { get; private set; }
    public DateTime? ExecutedAtUtc { get; private set; }
    public Guid? DestinationEmployeeId { get; private set; }
    public string? FailureReason { get; private set; }

    public DateTime CreatedAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public Guid? UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; private set; } = [];

    public List<EmployeeMovementChange> Changes { get; } = [];
    public List<EmployeeMovementAttachment> Attachments { get; } = [];

    public bool IsDraft => Status == EmployeeMovementStatus.Draft;

    public void EnsureDraft()
    {
        if (Status != EmployeeMovementStatus.Draft)
            throw new InvalidOperationException("Only draft employee movements can be changed.");
    }

    public void ApplyDraft(string movementNumber, Guid employeeId, Guid personId, Guid movementTypeId,
        Guid targetCompanyId, DateOnly effectiveDate, DateOnly? endDate, string? reason, string? remarks)
    {
        EnsureDraft();
        if (employeeId == Guid.Empty) throw new ArgumentException("Employee is required.");
        if (personId == Guid.Empty) throw new ArgumentException("Person identity is required.");
        if (movementTypeId == Guid.Empty) throw new ArgumentException("Movement type is required.");
        if (targetCompanyId == Guid.Empty) throw new ArgumentException("Target company is required.");
        if (effectiveDate == default) throw new ArgumentException("Effective date is required.");
        if (endDate < effectiveDate) throw new ArgumentException("End date must be on or after effective date.");

        var normalizedNumber = movementNumber?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedNumber))
            throw new ArgumentException("Movement number is required.");
        if (normalizedNumber.Length > 50)
            throw new ArgumentException("Movement number must be at most 50 characters.");
        if (!NumberPattern.IsMatch(normalizedNumber))
            throw new ArgumentException("Movement number may contain letters, digits, dots, hyphens, and underscores.");

        MovementNumber = normalizedNumber;
        NormalizedMovementNumber = normalizedNumber.ToUpperInvariant();
        EmployeeId = employeeId;
        PersonId = personId;
        MovementTypeId = movementTypeId;
        TargetCompanyId = targetCompanyId;
        EffectiveDate = effectiveDate;
        EndDate = endDate;
        Reason = NormalizeOptional(reason, 500, "Reason");
        Remarks = NormalizeOptional(remarks, 2000, "Remarks");
    }

    public void Revise()
    {
        EnsureDraft();
        Version++;
    }

    public void Cancel()
    {
        EnsureDraft();
        Status = EmployeeMovementStatus.Cancelled;
        Version++;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
            throw new ArgumentException($"{field} must be at most {maxLength} characters.");
        return trimmed;
    }
}

public sealed class EmployeeMovementChange
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid MovementId { get; set; }
    public string AttributeCode { get; set; } = string.Empty;
    public Guid? PreviousValueId { get; set; }
    public string? PreviousValueText { get; set; }
    public string? PreviousDisplay { get; set; }
    public Guid? NewValueId { get; set; }
    public string? NewValueText { get; set; }
    public string? NewDisplay { get; set; }
}

public sealed class EmployeeMovementAttachment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid MovementId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public Guid UploadedByUserId { get; set; }
    public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsRemoved { get; set; }
}
