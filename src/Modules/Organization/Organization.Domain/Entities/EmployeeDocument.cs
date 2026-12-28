namespace Organization.Domain.Entities;

public enum EmployeeDocumentStatus
{
    Active = 1,
    Archived = 2
}

public enum EmployeeDocumentVerificationStatus
{
    Pending = 1,
    Verified = 2,
    Rejected = 3,
    NeedsCorrection = 4
}

public enum EmployeeDocumentVerificationAction
{
    Submitted = 1,
    Verified = 2,
    Rejected = 3,
    CorrectionRequested = 4,
    Resubmitted = 5
}

public static class EmployeeDocumentRules
{
    public const int ExpiringSoonDays = 30;
    public const int DefaultMaxFileSizeBytes = 10 * 1024 * 1024;
    public const string DefaultAllowedExtensions = ".pdf,.jpg,.jpeg,.png,.docx";
    public static readonly string[] Categories =
    [
        "PERSONAL", "GOVERNMENT", "EDUCATIONAL", "PRE-EMPLOYMENT", "EMPLOYMENT",
        "PERSONNEL-ACTIONS", "EMPLOYEE-RELATIONS", "TRAINING", "MEDICAL", "SEPARATION", "OTHER"
    ];
    public static readonly string[] SupportedExtensions = [".pdf", ".jpg", ".jpeg", ".png", ".docx"];

    public static bool IsExpired(DateOnly? expirationDate, DateOnly today) =>
        expirationDate.HasValue && expirationDate.Value < today;

    public static bool IsExpiringSoon(DateOnly? expirationDate, DateOnly today, int reminderDays = ExpiringSoonDays) =>
        expirationDate.HasValue && expirationDate.Value >= today &&
        expirationDate.Value <= today.AddDays(reminderDays);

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
    public string Category { get; set; } = "OTHER";
    public bool IsRequired { get; set; }
    public bool AllowsEmployeeSelfService { get; set; }
    public Guid? RequiredDepartmentId { get; set; }
    public Guid? RequiredPositionId { get; set; }
    public Guid? RequiredEmploymentTypeId { get; set; }
    public Guid? RequiredEmploymentStatusId { get; set; }
    public int? DueWithinDays { get; set; }
    public int GracePeriodDays { get; set; }
    public bool AllowsExemption { get; set; }
    public bool RequiresExpiration { get; set; }
    public int ExpirationReminderDays { get; set; } = EmployeeDocumentRules.ExpiringSoonDays;
    public int? ValidityPeriodDays { get; set; }
    public long? MaxFileSizeBytes { get; set; }
    public string AllowedExtensions { get; set; } = EmployeeDocumentRules.DefaultAllowedExtensions;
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
        if (string.IsNullOrWhiteSpace(Category))
            throw new ArgumentException("Document category is required.");
        Category = Category.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(AllowedExtensions))
            throw new ArgumentException("At least one supported file extension is required.");
        var extensions = AllowedExtensions.Split(',', StringSplitOptions.TrimEntries |
            StringSplitOptions.RemoveEmptyEntries).Select(extension => extension.ToLowerInvariant()).ToArray();
        if (extensions.Distinct(StringComparer.Ordinal).Count() != extensions.Length)
            throw new ArgumentException("Document type extensions must be unique supported values.");
        AllowedExtensions = string.Join(",", extensions);
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Document type code and name are required.");
        if (Code.Length > 30) throw new ArgumentException("Document type code must be at most 30 characters.");
        if (Name.Length > 100) throw new ArgumentException("Document type name must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Document type description must be at most 500 characters.");
        if (!EmployeeDocumentRules.Categories.Contains(Category, StringComparer.Ordinal))
            throw new ArgumentException("Document category is not supported.");
        if (ValidityPeriodDays is <= 0 or > 36500)
            throw new ArgumentException("Validity period must be between 1 and 36500 days.");
        if (DueWithinDays is < 0 or > 36500)
            throw new ArgumentException("Requirement due period must be between 0 and 36500 days.");
        if (GracePeriodDays is < 0 or > 36500)
            throw new ArgumentException("Requirement grace period must be between 0 and 36500 days.");
        if (ExpirationReminderDays is < 0 or > 3650)
            throw new ArgumentException("Expiration reminder period must be between 0 and 3650 days.");
        if (!IsRequired && (RequiredDepartmentId.HasValue || RequiredPositionId.HasValue ||
                RequiredEmploymentTypeId.HasValue || RequiredEmploymentStatusId.HasValue ||
                DueWithinDays.HasValue || GracePeriodDays > 0 || AllowsExemption))
            throw new ArgumentException("Requirement scope, deadlines and exemptions require a required document type.");
        if (ValidityPeriodDays.HasValue && !RequiresExpiration)
            throw new ArgumentException("A validity period requires expiration tracking.");
        if (MaxFileSizeBytes is <= 0 or > 104857600)
            throw new ArgumentException("Document type file size limit must be between 1 byte and 100 MB.");
        if (string.IsNullOrWhiteSpace(AllowedExtensions) || AllowedExtensions.Length > 100)
            throw new ArgumentException("At least one supported file extension is required.");
        if (extensions.Any(extension => !EmployeeDocumentRules.SupportedExtensions.Contains(extension,
                StringComparer.Ordinal)))
            throw new ArgumentException("Document type extensions must be unique supported values.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') || !char.IsLetterOrDigit(Code[0]))
            throw new ArgumentException("Document type code may contain only letters, digits, hyphens, underscores or dots, and must start with a letter or digit.");
        if (SortOrder is < 0 or > 100000) throw new ArgumentException("Sort order must be between 0 and 100000.");
    }
}

public sealed class EmployeeDocumentRequirementExemption : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid DocumentTypeId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateOnly? ExpiresOn { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid? RevokedByUserId { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Reason = Reason.Trim();
        if (EmployeeId == Guid.Empty || DocumentTypeId == Guid.Empty)
            throw new ArgumentException("Employee and document type are required for an exemption.");
        if (string.IsNullOrWhiteSpace(Reason) || Reason.Length > 1000)
            throw new ArgumentException("An exemption reason is required and must be at most 1000 characters.");
        if (CreatedByUserId == Guid.Empty || CreatedAtUtc == default)
            throw new ArgumentException("Exemption actor and date are required.");
        if (ExpiresOn.HasValue && ExpiresOn.Value == default)
            throw new ArgumentException("Exemption expiration date is not valid.");
        if (IsActive && (RevokedByUserId.HasValue || RevokedAtUtc.HasValue))
            throw new ArgumentException("An active exemption cannot have revocation details.");
        if (!IsActive && (!RevokedByUserId.HasValue || !RevokedAtUtc.HasValue))
            throw new ArgumentException("A revoked exemption must record its actor and date.");
    }

    public void Revoke(Guid actorUserId, DateTime now)
    {
        if (!IsActive) throw new InvalidOperationException("The exemption is already revoked.");
        if (actorUserId == Guid.Empty) throw new ArgumentException("An exemption revoker is required.");
        IsActive = false;
        RevokedByUserId = actorUserId;
        RevokedAtUtc = now;
        Validate();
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
    public DateOnly? IssueDate { get; set; }
    public string? IssuingAuthority { get; set; }
    public DateOnly? ExpirationDate { get; set; }
    public string? Remarks { get; set; }
    public EmployeeDocumentVerificationStatus VerificationStatus { get; private set; } =
        EmployeeDocumentVerificationStatus.Verified;
    public EmployeeDocumentStatus Status { get; set; } = EmployeeDocumentStatus.Active;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<EmployeeDocumentVersion> Versions { get; } = [];
    public List<EmployeeDocumentVerificationHistory> VerificationHistory { get; } = [];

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
        if (IssueDate.HasValue && IssueDate.Value == default)
            throw new ArgumentException("Issue date is not valid.");
        IssuingAuthority = NormalizeText(IssuingAuthority);
        Remarks = NormalizeText(Remarks);
        if (IssuingAuthority is { Length: > 200 })
            throw new ArgumentException("Issuing authority must be at most 200 characters.");
        if (Remarks is { Length: > 1000 }) throw new ArgumentException("Remarks must be at most 1000 characters.");
        EmployeeDocumentRules.ValidateExpiration(ExpirationDate);
        if (IssueDate.HasValue && ExpirationDate.HasValue && ExpirationDate.Value < IssueDate.Value)
            throw new ArgumentException("Expiration date cannot be before the issue date.");
        if (!Enum.IsDefined(Status)) throw new ArgumentException("Document status is not valid.");
        if (!Enum.IsDefined(VerificationStatus))
            throw new ArgumentException("Document verification status is not valid.");
    }

    public void Replace(string originalFileName, string storageKey, string contentType, long fileSize,
        DateOnly? expirationDate, Guid actorUserId, DateTime now, DateOnly? issueDate = null,
        string? issuingAuthority = null, string? remarks = null)
    {
        if (actorUserId == Guid.Empty) throw new ArgumentException("Document uploader is required.");
        OriginalFileName = originalFileName;
        StorageKey = storageKey;
        ContentType = contentType;
        FileSize = fileSize;
        UploadedByUserId = actorUserId;
        UploadedAtUtc = now;
        IssueDate = issueDate ?? IssueDate;
        IssuingAuthority = NormalizeText(issuingAuthority) ?? IssuingAuthority;
        ExpirationDate = expirationDate;
        Remarks = NormalizeText(remarks) ?? Remarks;
        Status = EmployeeDocumentStatus.Active;
        VerificationStatus = EmployeeDocumentVerificationStatus.Pending;
        Validate();
    }

    public void UpdateMetadata(Guid documentTypeId, DateOnly? expirationDate, Guid actorUserId, DateTime now,
        DateOnly? issueDate = null, string? issuingAuthority = null, string? remarks = null)
    {
        if (documentTypeId == Guid.Empty) throw new ArgumentException("Document type is required.");
        if (issueDate.HasValue && issueDate.Value == default)
            throw new ArgumentException("Issue date is not valid.");
        EmployeeDocumentRules.ValidateExpiration(expirationDate);
        DocumentTypeId = documentTypeId;
        IssueDate = issueDate;
        IssuingAuthority = NormalizeText(issuingAuthority);
        ExpirationDate = expirationDate;
        Remarks = NormalizeText(remarks);
        Validate();
    }

    private static string? NormalizeText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public void SetVerificationStatus(EmployeeDocumentVerificationStatus status)
    {
        if (!Enum.IsDefined(status) || status == EmployeeDocumentVerificationStatus.Pending)
            throw new ArgumentException("Document verification decision is not valid.");
        VerificationStatus = status;
        Validate();
    }

    public void SubmitForVerification() =>
        VerificationStatus = EmployeeDocumentVerificationStatus.Pending;

    public void SetStatus(EmployeeDocumentStatus status, Guid actorUserId, DateTime now)
    {
        if (!Enum.IsDefined(status)) throw new ArgumentException("Document status is not valid.");
        Status = status;
        Validate();
    }

}

public sealed class EmployeeDocumentVerificationHistory : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public EmployeeDocumentVerificationStatus Status { get; set; }
    public EmployeeDocumentVerificationAction Action { get; set; }
    public string? Reason { get; set; }
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; }

    public void Validate()
    {
        if (DocumentId == Guid.Empty) throw new ArgumentException("Document is required for verification history.");
        if (!Enum.IsDefined(Status)) throw new ArgumentException("Document verification status is not valid.");
        if (!Enum.IsDefined(Action)) throw new ArgumentException("Document verification action is not valid.");
        if (ActorUserId == Guid.Empty) throw new ArgumentException("Verification actor is required.");
        if (OccurredAtUtc == default) throw new ArgumentException("Verification timestamp is required.");
        Reason = string.IsNullOrWhiteSpace(Reason) ? null : Reason.Trim();
        if (Reason is { Length: > 1000 }) throw new ArgumentException("Verification reason must be at most 1000 characters.");
        if ((Status is EmployeeDocumentVerificationStatus.Rejected or EmployeeDocumentVerificationStatus.NeedsCorrection) &&
            string.IsNullOrWhiteSpace(Reason))
            throw new ArgumentException("A reason is required for rejection or correction.");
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
    public string? ContentSha256 { get; set; }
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
        if (ContentSha256 is not null &&
            (ContentSha256.Length != 64 || !ContentSha256.All(Uri.IsHexDigit)))
            throw new ArgumentException("Document checksum must be a SHA-256 hexadecimal value.");
        if (UploadedByUserId == Guid.Empty) throw new ArgumentException("Document uploader is required.");
        if (UploadedAtUtc == default) throw new ArgumentException("Document upload date is required.");
    }
}
