namespace PersonnelManagement.Domain;

/// <summary>An append-only snapshot of a persisted contract revision.</summary>
public sealed class EmploymentContractVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public Guid ContractId { get; init; }
    public int Version { get; init; }
    public string SnapshotJson { get; init; } = string.Empty;
    public DateTime RecordedAtUtc { get; init; } = DateTime.UtcNow;
    public Guid? RecordedByUserId { get; init; }
}

public sealed class EmploymentContractAttachment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public Guid ContractId { get; init; }
    public string FileName { get; init; } = string.Empty;
    public string StorageKey { get; init; } = string.Empty;
    public string ContentType { get; init; } = string.Empty;
    public long FileSize { get; init; }
    public DateTime UploadedAtUtc { get; init; } = DateTime.UtcNow;
    public Guid? UploadedByUserId { get; init; }
    public bool IsRemoved { get; set; }
}

public sealed class ContractApprovalReceipt
{
    public Guid EventId { get; init; }
    public Guid CompanyId { get; init; }
    public Guid ContractId { get; init; }
    public Guid SubmissionKey { get; init; }
    public Guid RequestId { get; init; }
}
