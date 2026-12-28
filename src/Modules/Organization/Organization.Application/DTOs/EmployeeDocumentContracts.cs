using System.ComponentModel.DataAnnotations;
using Organization.Domain.Entities;

namespace Organization.Application.DTOs;

public sealed class EmployeeDocumentTypeRequest
{
    [Required, MaxLength(30)] public string Code { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string Name { get; init; } = string.Empty;
    [MaxLength(500)] public string? Description { get; init; }
    [Required, MaxLength(30)] public string Category { get; init; } = "OTHER";
    public bool IsRequired { get; init; }
    public bool AllowsEmployeeSelfService { get; init; }
    public Guid? RequiredDepartmentId { get; init; }
    public Guid? RequiredPositionId { get; init; }
    public Guid? RequiredEmploymentTypeId { get; init; }
    public Guid? RequiredEmploymentStatusId { get; init; }
    [Range(0, 36500)] public int? DueWithinDays { get; init; }
    [Range(0, 36500)] public int GracePeriodDays { get; init; }
    public bool AllowsExemption { get; init; }
    public bool RequiresExpiration { get; init; }
    [Range(0, 3650)] public int ExpirationReminderDays { get; init; } = EmployeeDocumentRules.ExpiringSoonDays;
    [Range(1, 36500)] public int? ValidityPeriodDays { get; init; }
    [Range(1, 104857600)] public long? MaxFileSizeBytes { get; init; }
    [Required, MaxLength(100)] public string AllowedExtensions { get; init; } = EmployeeDocumentRules.DefaultAllowedExtensions;
    public bool IsActive { get; init; } = true;
    [Range(0, 100000)] public int SortOrder { get; init; }
    public byte[]? RowVersion { get; init; }

    public EmployeeDocumentType ToCandidate(Guid id) => new()
    {
        Id = id,
        Code = Code,
        Name = Name,
        Description = Description,
        Category = Category,
        IsRequired = IsRequired,
        AllowsEmployeeSelfService = AllowsEmployeeSelfService,
        RequiredDepartmentId = RequiredDepartmentId,
        RequiredPositionId = RequiredPositionId,
        RequiredEmploymentTypeId = RequiredEmploymentTypeId,
        RequiredEmploymentStatusId = RequiredEmploymentStatusId,
        DueWithinDays = DueWithinDays,
        GracePeriodDays = GracePeriodDays,
        AllowsExemption = AllowsExemption,
        RequiresExpiration = RequiresExpiration,
        ExpirationReminderDays = ExpirationReminderDays,
        ValidityPeriodDays = ValidityPeriodDays,
        MaxFileSizeBytes = MaxFileSizeBytes,
        AllowedExtensions = AllowedExtensions,
        IsActive = IsActive,
        SortOrder = SortOrder
    };
}

public sealed record EmployeeDocumentTypeStatusRequest([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record EmployeeDocumentTypeResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    string Category,
    bool IsRequired,
    bool AllowsEmployeeSelfService,
    Guid? RequiredDepartmentId,
    Guid? RequiredPositionId,
    Guid? RequiredEmploymentTypeId,
    Guid? RequiredEmploymentStatusId,
    int? DueWithinDays,
    int GracePeriodDays,
    bool AllowsExemption,
    bool RequiresExpiration,
    int ExpirationReminderDays,
    int? ValidityPeriodDays,
    long? MaxFileSizeBytes,
    string AllowedExtensions,
    bool IsActive,
    int SortOrder,
    int DocumentCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    byte[] RowVersion);

public sealed record EmployeeDocumentFileInput(Stream Content, string FileName, string? ContentType, long Length);

public sealed class EmployeeDocumentUpdateRequest
{
    public Guid DocumentTypeId { get; init; }
    public DateOnly? IssueDate { get; init; }
    [MaxLength(200)] public string? IssuingAuthority { get; init; }
    public DateOnly? ExpirationDate { get; init; }
    [MaxLength(1000)] public string? Remarks { get; init; }
    public byte[]? RowVersion { get; init; }
}

public sealed record EmployeeDocumentStatusRequest([Required] string Status, [Required] byte[] RowVersion);

public sealed class EmployeeDocumentVerificationRequest
{
    [Required, MaxLength(30)] public string Decision { get; init; } = string.Empty;
    [MaxLength(1000)] public string? Reason { get; init; }
    [Required] public byte[]? RowVersion { get; init; }
}

public sealed class EmployeeDocumentDeleteRequest
{
    public byte[]? RowVersion { get; init; }
}

public sealed record EmployeeDocumentVersionResponse(
    Guid Id,
    int VersionNumber,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    Guid UploadedByUserId,
    DateTime UploadedAtUtc,
    DateTime CreatedAtUtc);

public sealed record EmployeeDocumentVerificationHistoryResponse(
    string Status,
    string Action,
    string? Reason,
    Guid ActorUserId,
    DateTime OccurredAtUtc);

public sealed class EmployeeDocumentRequirementExemptionRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
    public DateOnly? ExpiresOn { get; init; }
}

public sealed record EmployeeDocumentRequirementExemptionResponse(
    Guid Id,
    Guid EmployeeId,
    Guid DocumentTypeId,
    string Reason,
    DateOnly? ExpiresOn,
    string Status,
    DateTime CreatedAtUtc,
    byte[] RowVersion);

public sealed record EmployeeDocumentRequirementExemptionStatusRequest([Required] byte[] RowVersion);

public sealed record EmployeeDocumentResponse(
    Guid Id,
    Guid EmployeeId,
    Guid DocumentTypeId,
    string DocumentTypeCode,
    string DocumentTypeName,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    Guid UploadedByUserId,
    DateTime UploadedAtUtc,
    DateOnly? IssueDate,
    string? IssuingAuthority,
    DateOnly? ExpirationDate,
    string? Remarks,
    string VerificationStatus,
    EmployeeDocumentVerificationHistoryResponse[] VerificationHistory,
    string Status,
    bool IsExpired,
    bool IsExpiringSoon,
    int VersionCount,
    Guid CurrentVersionId,
    EmployeeDocumentVersionResponse[] Versions,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    byte[] RowVersion)
{
    public static EmployeeDocumentResponse From(EmployeeDocument document, DateOnly today,
        bool includeVerificationReasons = false) => new(
        document.Id,
        document.EmployeeId,
        document.DocumentTypeId,
        document.DocumentType?.Code ?? string.Empty,
        document.DocumentType?.Name ?? string.Empty,
        document.OriginalFileName,
        document.ContentType,
        document.FileSize,
        document.UploadedByUserId,
        document.UploadedAtUtc,
        document.IssueDate,
        document.IssuingAuthority,
        document.ExpirationDate,
        document.Remarks,
        document.VerificationStatus.ToString(),
        document.VerificationHistory.OrderBy(h => h.OccurredAtUtc)
            .ThenBy(h => h.Id)
            .Select(h => new EmployeeDocumentVerificationHistoryResponse(h.Status.ToString(), h.Action.ToString(),
                includeVerificationReasons ? h.Reason : null, h.ActorUserId, h.OccurredAtUtc)).ToArray(),
        document.Status.ToString(),
        EmployeeDocumentRules.IsExpired(document.ExpirationDate, today),
        EmployeeDocumentRules.IsExpiringSoon(document.ExpirationDate, today,
            document.DocumentType?.ExpirationReminderDays ?? EmployeeDocumentRules.ExpiringSoonDays),
        document.Versions.Count,
        document.Versions.OrderByDescending(v => v.VersionNumber).Select(v => v.Id).FirstOrDefault(),
        document.Versions.OrderByDescending(v => v.VersionNumber)
            .Select(v => new EmployeeDocumentVersionResponse(v.Id, v.VersionNumber, v.OriginalFileName,
                v.ContentType, v.FileSize, v.UploadedByUserId, v.UploadedAtUtc, v.CreatedAtUtc))
            .ToArray(),
        document.CreatedAtUtc,
        document.UpdatedAtUtc,
        document.RowVersion);
}

public sealed record EmployeeDocumentContent(Stream Content, string ContentType, string FileName, long FileSize);
