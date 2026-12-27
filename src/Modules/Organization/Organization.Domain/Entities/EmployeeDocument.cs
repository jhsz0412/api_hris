namespace Organization.Domain.Entities;

public enum EmployeeDocumentStatus
{
    Active = 1,
    Archived = 2
}

public static class EmployeeDocumentRules
{
    public const int ExpiringSoonDays = 30;

    public static bool IsExpired(DateOnly? expirationDate, DateOnly today) =>
        expirationDate.HasValue && expirationDate.Value < today;

    public static bool IsExpiringSoon(DateOnly? expirationDate, DateOnly today) =>
        expirationDate.HasValue && expirationDate.Value >= today &&
        expirationDate.Value <= today.AddDays(ExpiringSoonDays);

    public static void ValidateExpiration(DateOnly? expirationDate)
    {
        if (expirationDate.HasValue && expirationDate.Value == default)
            throw new ArgumentException("Expiration date is not valid.");
    }
}

public sealed class EmployeeDocumentType : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsRequired { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Code = Code.Trim().ToUpperInvariant();
        Name = Name.Trim();
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Document type code and name are required.");
        if (Code.Length > 30) throw new ArgumentException("Document type code must be at most 30 characters.");
        if (Name.Length > 100) throw new ArgumentException("Document type name must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Document type description must be at most 500 characters.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') || !char.IsLetterOrDigit(Code[0]))
            throw new ArgumentException("Document type code may contain only letters, digits, hyphens, underscores or dots, and must start with a letter or digit.");
        if (SortOrder is < 0 or > 100000) throw new ArgumentException("Sort order must be between 0 and 100000.");
    }
}

public sealed class EmployeeDocument : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid DocumentTypeId { get; set; }
    public EmployeeDocumentType DocumentType { get; set; } = null!;
    public string OriginalFileName { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public Guid UploadedByUserId { get; set; }
    public DateTime UploadedAtUtc { get; set; }
    public DateOnly? ExpirationDate { get; set; }
    public EmployeeDocumentStatus Status { get; set; } = EmployeeDocumentStatus.Active;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<EmployeeDocumentVersion> Versions { get; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a document.");
        if (DocumentTypeId == Guid.Empty) throw new ArgumentException("Document type is required.");
        if (string.IsNullOrWhiteSpace(OriginalFileName) || OriginalFileName.Length > 255)
            throw new ArgumentException("Document file name is required and must be at most 255 characters.");
        if (string.IsNullOrWhiteSpace(StorageKey) || StorageKey.Length > 500)
            throw new ArgumentException("Document storage key is required and must be at most 500 characters.");
        if (string.IsNullOrWhiteSpace(ContentType) || ContentType.Length > 100)
            throw new ArgumentException("Document content type is required and must be at most 100 characters.");
        if (FileSize <= 0) throw new ArgumentException("Document file size must be greater than zero.");
        if (UploadedByUserId == Guid.Empty) throw new ArgumentException("Document uploader is required.");
        if (UploadedAtUtc == default) throw new ArgumentException("Document upload date is required.");
        EmployeeDocumentRules.ValidateExpiration(ExpirationDate);
        if (!Enum.IsDefined(Status)) throw new ArgumentException("Document status is not valid.");
    }

    public void Replace(string originalFileName, string storageKey, string contentType, long fileSize,
        DateOnly? expirationDate, Guid actorUserId, DateTime now)
    {
        if (actorUserId == Guid.Empty) throw new ArgumentException("Document uploader is required.");
        OriginalFileName = originalFileName;
        StorageKey = storageKey;
        ContentType = contentType;
        FileSize = fileSize;
        UploadedByUserId = actorUserId;
        UploadedAtUtc = now;
        ExpirationDate = expirationDate;
        Status = EmployeeDocumentStatus.Active;
        Validate();
    }

    public void UpdateMetadata(Guid documentTypeId, DateOnly? expirationDate, Guid actorUserId, DateTime now)
    {
        if (documentTypeId == Guid.Empty) throw new ArgumentException("Document type is required.");
        EmployeeDocumentRules.ValidateExpiration(expirationDate);
        DocumentTypeId = documentTypeId;
        ExpirationDate = expirationDate;
        Validate();
    }

    public void SetStatus(EmployeeDocumentStatus status, Guid actorUserId, DateTime now)
    {
        if (!Enum.IsDefined(status)) throw new ArgumentException("Document status is not valid.");
        Status = status;
        Validate();
    }
}

public sealed class EmployeeDocumentVersion : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public int VersionNumber { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public Guid UploadedByUserId { get; set; }
    public DateTime UploadedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (DocumentId == Guid.Empty) throw new ArgumentException("Document is required for a document version.");
        if (VersionNumber < 1) throw new ArgumentException("Document version number must be at least 1.");
        if (string.IsNullOrWhiteSpace(OriginalFileName) || OriginalFileName.Length > 255)
            throw new ArgumentException("Document file name is required and must be at most 255 characters.");
        if (string.IsNullOrWhiteSpace(StorageKey) || StorageKey.Length > 500)
            throw new ArgumentException("Document storage key is required and must be at most 500 characters.");
        if (string.IsNullOrWhiteSpace(ContentType) || ContentType.Length > 100)
            throw new ArgumentException("Document content type is required and must be at most 100 characters.");
        if (FileSize <= 0) throw new ArgumentException("Document file size must be greater than zero.");
        if (UploadedByUserId == Guid.Empty) throw new ArgumentException("Document uploader is required.");
        if (UploadedAtUtc == default) throw new ArgumentException("Document upload date is required.");
    }
}
