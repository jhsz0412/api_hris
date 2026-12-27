using System.ComponentModel.DataAnnotations;
using Leave.Domain;

namespace Leave.Application;

public interface ILeaveApplicationRepository
{
    Task<T> WriteAsync<T>(Guid companyId, Func<Task<T>> change, CancellationToken ct);
    Task<LeaveApplication?> FindAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<LeaveApplication[]> ListAsync(Guid companyId, Guid? employeeId, Guid? authorUserId, int offset, CancellationToken ct);
    Task<bool> OverlapsAsync(Guid companyId, Guid employeeId, Guid? exceptId, LeaveCalculation calculation, CancellationToken ct);
    Task<bool> PeriodHasApplicationsAsync(Guid companyId, Guid periodId, CancellationToken ct);
    void Add(LeaveApplication application);
    void Remove(LeaveApplication application);
    Task<LeaveAttachment[]> AttachmentsAsync(Guid companyId, Guid applicationId, CancellationToken ct);
    Task<LeaveAttachment?> AttachmentAsync(Guid companyId, Guid applicationId, Guid attachmentId, bool download, CancellationToken ct);
    void AddAttachment(LeaveAttachment attachment);
    void RemoveAttachment(LeaveAttachment attachment);
}

public sealed record LeaveDraftInput(Guid LeaveTypeId, Guid? EmployeeId, DateOnly StartDate, DateOnly EndDate,
    LeaveDaySelection[]? Days, string? Reason, byte[]? RowVersion, Guid? ApplicationId = null);

public sealed record LeaveApplicationTypeOption(Guid Id, string Name, bool RequiresBalance, bool RequiresAttachment);
public sealed record LeaveApplicationOptions(Guid? EmployeeId, LeaveApplicationTypeOption[] LeaveTypes,
    LeaveBalanceEmployeeOption[] Employees, DateOnly LocalToday);
public sealed record LeaveApplicationPreview(Guid PeriodId, string PeriodName, decimal TotalDays,
    LeaveCalculatedDay[] Days, bool RequiresAttachment);
public sealed record LeaveApplicationSummary(Guid Id, Guid EmployeeId, Guid LeaveTypeId, string LeaveTypeName,
    DateOnly StartDate, DateOnly EndDate, decimal TotalDays, string Status);
public sealed record LeaveAttachmentInfo(Guid Id, string FileName, string ContentType, long Length, DateTime UploadedAtUtc);
public sealed record LeaveApplicationDetails(LeaveApplicationSummary Application, Guid PeriodId, string Reason,
    bool HasExplicitDays, LeaveCalculatedDay[] Days, LeaveAttachmentInfo[] Attachments, byte[] RowVersion, string? SubmissionError = null);
public sealed record LeaveAttachmentFile(string FileName, string ContentType, byte[] Bytes);
public sealed record LeaveRowVersionInput([Required] byte[] RowVersion);
