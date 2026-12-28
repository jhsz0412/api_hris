using System.ComponentModel.DataAnnotations;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed record PersonnelEmployeeRecord(Guid Id, string EmployeeNumber, string Name, bool IsArchived, string EmploymentStatusName = "");
public sealed record PersonnelEmployeeOption(Guid Id, string EmployeeNumber, string Name);
public sealed record EmploymentContractTypeOption(Guid Id, string Code, string Name);
public sealed record EmploymentContractOptions(PersonnelEmployeeOption[] Employees,
    EmploymentContractTypeOption[] ContractTypes, PersonnelReferenceOption[] Departments, PersonnelReferenceOption[] Positions);
public sealed record PersonnelReferenceOption(Guid Id, string Name);

public interface IPersonnelEmployeeDirectory
{
    Task ValidateAssignmentAsync(Guid companyId, Guid? departmentId, Guid? positionId, CancellationToken ct);
    Task<(PersonnelReferenceOption[] Departments, PersonnelReferenceOption[] Positions)> AssignmentOptionsAsync(Guid companyId, CancellationToken ct);
    Task<PersonnelEmployeeRecord[]> ListAsync(Guid companyId, bool includeArchived, CancellationToken ct);
    Task<PersonnelEmployeeRecord[]> FindAsync(Guid companyId, Guid[] employeeIds, CancellationToken ct);
}

public sealed record EmploymentContractResponse(Guid Id, string ContractNumber, Guid EmployeeId, string EmployeeName,
    string EmployeeNumber, Guid ContractTypeId, string ContractTypeName, string ContractTypeCode, DateOnly StartDate,
    DateOnly? EndDate, DateOnly? ProbationStartDate, DateOnly? ProbationEndDate, string? Notes, string Status,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion,
    DateOnly? SignedDate, Guid? DepartmentId, Guid? PositionId, string? JobTitle, string? Terms,
    string? Remarks, Guid? PreviousContractId, bool IsPrimary, int Version,
    string Kind, Guid? ApprovalRequestId, Guid? SignedByUserId, Guid? SignedAttachmentId,
    DateOnly? ActivatedDate, DateOnly? TerminationDate, string? TerminationReason, Guid? SupersededByContractId,
    string? EmploymentStatusName);

public sealed record EmploymentContractInput([Required] string ContractNumber, Guid EmployeeId, Guid ContractTypeId,
    DateOnly StartDate, DateOnly? EndDate, DateOnly? ProbationStartDate, DateOnly? ProbationEndDate, string? Notes,
    byte[]? RowVersion, DateOnly? SignedDate = null, Guid? DepartmentId = null, Guid? PositionId = null,
    string? JobTitle = null, string? Terms = null, string? Remarks = null, Guid? PreviousContractId = null,
    bool IsPrimary = true, EmploymentContractKind Kind = EmploymentContractKind.New);

public sealed record ContractSignatureInput(DateOnly SignedDate, Guid SignedAttachmentId, byte[]? RowVersion);
public sealed record ContractTerminationInput(DateOnly TerminationDate, string Reason, byte[]? RowVersion);

public sealed record ContractVersionInput(byte[]? RowVersion);
public sealed record EmploymentContractFilter(Guid? EmployeeId = null, string? Status = null,
    DateOnly? ExpiresFrom = null, DateOnly? ExpiresTo = null);
public sealed record ContractAttachmentResponse(Guid Id, string FileName, string ContentType, long FileSize, DateTime UploadedAtUtc);
public sealed record ContractVersionResponse(Guid Id, int Version, string SnapshotJson, DateTime RecordedAtUtc);
public sealed record ContractUpload(Stream Content, string FileName, long Length);
public sealed record StoredContractFile(string StorageKey, string FileName, string ContentType, long FileSize);
public interface IContractFileStorage
{
    Task<StoredContractFile> SaveAsync(Guid companyId, Guid contractId, ContractUpload file, CancellationToken ct);
    Task<Stream?> OpenAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public interface IEmploymentContractRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);

    Task<EmploymentContract[]> ListAsync(Guid companyId, CancellationToken ct);
    Task<EmploymentContract?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> ContractNumberExistsAsync(Guid companyId, string normalizedContractNumber, Guid? exceptId,
        CancellationToken ct);
    void Add(EmploymentContract contract);
    Task<EmploymentContractVersion[]> VersionsAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EmploymentContractAttachment[]> AttachmentsAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EmploymentContractAttachment?> AttachmentAsync(Guid companyId, Guid id, Guid attachmentId, bool track, CancellationToken ct);
    void AddAttachment(EmploymentContractAttachment attachment);
    Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct);
    Task<EmploymentContract[]> DueAsync(CancellationToken ct);
    Task<ContractApprovalReceipt?> ReceiptAsync(Guid companyId, Guid eventId, CancellationToken ct);
    void AddReceipt(ContractApprovalReceipt receipt);
}
