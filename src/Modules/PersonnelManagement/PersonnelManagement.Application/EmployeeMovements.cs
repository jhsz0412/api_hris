using System.ComponentModel.DataAnnotations;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed record PersonnelCompanyOption(Guid Id, string Code, string Name);
public sealed record EmployeeMovementTypeOption(Guid Id, string Code, string Name);

public sealed record PersonnelEmployeeMovementSnapshot(
    Guid Id,
    Guid PersonId,
    string EmployeeNumber,
    string Name,
    bool IsArchived,
    Guid CompanyId,
    string CompanyName,
    Guid DepartmentId,
    string DepartmentName,
    Guid PositionId,
    string PositionName,
    Guid EmploymentTypeId,
    string EmploymentTypeName,
    Guid EmploymentStatusId,
    string EmploymentStatusName,
    Guid? ReportsToEmployeeId,
    string? ReportsToEmployeeName,
    Guid? WorkLocationId,
    string? WorkLocationName,
    DateOnly CurrentEmploymentStartDate,
    DateOnly? RegularizationDate);

public sealed record MovementTargetOptions(
    PersonnelReferenceOption[] Departments,
    PersonnelReferenceOption[] Positions,
    PersonnelReferenceOption[] EmploymentTypes,
    PersonnelReferenceOption[] EmploymentStatuses,
    PersonnelReferenceOption[] WorkLocations,
    PersonnelEmployeeOption[] Supervisors);

public sealed record ResolvedMovementTargets(
    string CompanyName,
    string? DepartmentName,
    string? PositionName,
    string? EmploymentTypeName,
    string? EmploymentStatusName,
    string? ReportsToEmployeeName,
    string? WorkLocationName);

public sealed record EmployeeMovementOptions(
    PersonnelEmployeeMovementSnapshot[] Employees,
    EmployeeMovementTypeOption[] MovementTypes,
    PersonnelCompanyOption[] TargetCompanies,
    Guid TargetCompanyId,
    PersonnelReferenceOption[] Departments,
    PersonnelReferenceOption[] Positions,
    PersonnelReferenceOption[] EmploymentTypes,
    PersonnelReferenceOption[] EmploymentStatuses,
    PersonnelReferenceOption[] WorkLocations,
    PersonnelEmployeeOption[] Supervisors);

public sealed record EmployeeMovementChangeResponse(
    Guid Id,
    string AttributeCode,
    Guid? PreviousValueId,
    string? PreviousValueText,
    string? PreviousDisplay,
    Guid? NewValueId,
    string? NewValueText,
    string? NewDisplay);

public sealed record EmployeeMovementResponse(
    Guid Id,
    string MovementNumber,
    Guid CompanyId,
    string CompanyName,
    Guid TargetCompanyId,
    string TargetCompanyName,
    bool IsCrossCompany,
    Guid EmployeeId,
    Guid PersonId,
    string EmployeeName,
    string EmployeeNumber,
    Guid MovementTypeId,
    string MovementTypeCode,
    string MovementTypeName,
    DateOnly EffectiveDate,
    DateOnly? EndDate,
    string? Reason,
    string? Remarks,
    string Status,
    int Version,
    Guid? ApprovalRequestId,
    DateOnly? ExecutedDate,
    DateTime? ExecutedAtUtc,
    Guid? DestinationEmployeeId,
    bool DestinationSetupRequired,
    string? DestinationSetupNotes,
    string? FailureReason,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    byte[] RowVersion,
    EmployeeMovementChangeResponse[] Changes);

public sealed record EmployeeMovementInput(
    [Required] string MovementNumber,
    Guid EmployeeId,
    Guid MovementTypeId,
    Guid? TargetCompanyId,
    DateOnly EffectiveDate,
    DateOnly? EndDate,
    string? Reason,
    string? Remarks,
    Guid? TargetDepartmentId = null,
    Guid? TargetPositionId = null,
    Guid? TargetEmploymentTypeId = null,
    Guid? TargetEmploymentStatusId = null,
    Guid? TargetReportsToEmployeeId = null,
    Guid? TargetWorkLocationId = null,
    DateOnly? TargetRegularizationDate = null,
    byte[]? RowVersion = null);

public sealed record EmployeeMovementFilter(
    Guid? EmployeeId = null,
    Guid? MovementTypeId = null,
    string? Status = null,
    Guid? TargetCompanyId = null,
    DateOnly? EffectiveFrom = null,
    DateOnly? EffectiveTo = null);

public sealed record MovementVersionInput(byte[]? RowVersion);
public sealed record MovementAttachmentResponse(Guid Id, string FileName, string ContentType, long FileSize, DateTime UploadedAtUtc);

public interface IPersonnelMovementDirectory
{
    Task<PersonnelEmployeeMovementSnapshot[]> ListMovementEmployeesAsync(Guid companyId, bool includeArchived, CancellationToken ct);
    Task<PersonnelEmployeeMovementSnapshot?> FindMovementEmployeeAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    Task<PersonnelCompanyOption[]> ListCompaniesAsync(Guid[] companyIds, CancellationToken ct);
    Task<MovementTargetOptions> TargetOptionsAsync(Guid targetCompanyId, CancellationToken ct);
    Task<ResolvedMovementTargets> ValidateAndResolveTargetsAsync(Guid targetCompanyId, Guid? departmentId, Guid? positionId,
        Guid? employmentTypeId, Guid? employmentStatusId, Guid? reportsToEmployeeId, Guid? workLocationId, CancellationToken ct);
}

public sealed record MovementExecutionResult(Guid? DestinationEmployeeId, bool DestinationSetupRequired, string? DestinationSetupNotes);

public interface IPersonnelMovementExecutor
{
    Task<MovementExecutionResult> ExecuteAsync(EmployeeMovement movement, string movementTypeCode, Guid? actorUserId, CancellationToken ct);
}

public interface IEmployeeMovementRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);
    Task<EmployeeMovement[]> ListAsync(Guid companyId, CancellationToken ct);
    Task<EmployeeMovement?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> MovementNumberExistsAsync(Guid companyId, string normalizedMovementNumber, Guid? exceptId, CancellationToken ct);
    void Add(EmployeeMovement movement);
    void RemoveChanges(IEnumerable<EmployeeMovementChange> changes);
    Task<EmployeeMovementAttachment[]> AttachmentsAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<EmployeeMovementAttachment?> AttachmentAsync(Guid companyId, Guid id, Guid attachmentId, bool track, CancellationToken ct);
    void AddAttachment(EmployeeMovementAttachment attachment);
    Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct);
    Task<EmployeeMovement[]> DueAsync(CancellationToken ct);
    Task<MovementApprovalReceipt?> ReceiptAsync(Guid companyId, Guid eventId, CancellationToken ct);
    void AddReceipt(MovementApprovalReceipt receipt);
}
