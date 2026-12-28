using Recruitment.Domain;

namespace Recruitment.Application;

public record ManpowerInput(ManpowerDetails Details, CompensationRange? Compensation, bool ClearCompensation, byte[]? RowVersion);
public record CompensationRange(decimal? Minimum, decimal? Maximum, string? Currency);
public record ManpowerCommand(byte[]? RowVersion, string? Reason);
public record ManpowerOption(Guid Id, string Name);
public record DepartmentPositionOption(Guid DepartmentId, Guid PositionId, string Name, int? AuthorizedHeadcount, int ActiveEmployees);
public record ReplacementOption(Guid Id, string Name, Guid DepartmentId, Guid PositionId, bool OccupiesHeadcount, DateOnly? SeparationDate);
public record ManpowerOrgOptions(ManpowerOption[] Departments, DepartmentPositionOption[] Positions, ManpowerOption[] EmploymentTypes,
    ReplacementOption[] Employees, DateOnly Today);
public record ManpowerPositionChoice(Guid DepartmentId, Guid PositionId, string Name);
public record ManpowerReplacementChoice(Guid Id, string Name, Guid DepartmentId, Guid PositionId);
public record ManpowerOptions(ManpowerOption[] Departments, ManpowerPositionChoice[] Positions, ManpowerOption[] EmploymentTypes,
    ManpowerReplacementChoice[] Employees, DateOnly Today, ManpowerOption[] Reasons, ManpowerOption[] Priorities, bool CanEditCompensation);
public record ManpowerSummary(Guid Id, string Number, Guid RequesterEmployeeId, Guid DepartmentId, Guid PositionId,
    int RequestedHeadcount, int? ApprovedHeadcount, DateOnly TargetHiringDate, string Status, DateTime CreatedAtUtc);
public record ManpowerHistoryItem(string Status, string Action, DateTime OccurredAtUtc, Guid? UserId,
    Guid? ApprovalRequestId, string? Note);
public record ManpowerAttachmentItem(Guid Id, string FileName, string ContentType, long Size, DateTime UploadedAtUtc);
public record ManpowerResponse(ManpowerSummary Summary, ManpowerDetails Details, CompensationRange? Compensation,
    Guid? ApprovalRequestId, int? ApprovalWorkflowVersion, string? PendingClosure, ManpowerHistoryItem[] History,
    ManpowerAttachmentItem[] Attachments, byte[] RowVersion);
public record ManpowerUpload(Stream Content, long Length, string FileName);
public record StoredManpowerFile(string Key, string Name, string ContentType, long Size);
public record ManpowerFileContent(Stream Stream, string FileName, string ContentType);

public interface IManpowerDirectory
{
    Task<ManpowerOrgOptions> OptionsAsync(RecruitmentActor actor, bool mine, CancellationToken ct);
}

public interface IManpowerFileStorage
{
    Task<StoredManpowerFile> SaveAsync(Guid companyId, Guid requestId, ManpowerUpload upload, CancellationToken ct);
    Task<Stream?> OpenAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public interface IManpowerRepository
{
    Task<ManpowerRequest[]> ListAsync(Guid companyId, Guid? employeeId, int offset, CancellationToken ct);
    Task<ManpowerRequest?> FindAsync(Guid companyId, Guid requestId, bool track, CancellationToken ct);
    Task<ManpowerHistory[]> HistoryAsync(Guid companyId, Guid requestId, CancellationToken ct);
    Task<ManpowerAttachment[]> AttachmentsAsync(Guid companyId, Guid requestId, CancellationToken ct);
    Task<ManpowerAttachment?> AttachmentAsync(Guid companyId, Guid requestId, Guid id, CancellationToken ct);
    Task<bool> HasReceiptAsync(Guid companyId, Guid eventId, CancellationToken ct);
    void Add(ManpowerRequest request);
    void Add(ManpowerHistory history);
    void Add(ManpowerAttachment attachment);
    void Add(ManpowerOutcomeReceipt receipt);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}
