using System.ComponentModel.DataAnnotations;
using Leave.Domain;
using Organization.Application.Interfaces;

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
    Task<LeaveApplication[]> ListCompanyAsync(Guid companyId, LeaveAdminFilter filter, CancellationToken ct);
    Task<LeaveApplicationCounts> CountsAsync(Guid companyId, Guid[]? employees, DateOnly today, CancellationToken ct);
    Task<LeaveCalendarDate[]> ApprovedDaysAsync(Guid companyId, Guid[]? employees, DateOnly from, DateOnly to, CancellationToken ct);
    Task<LeaveApplicationEvent[]> HistoryAsync(Guid companyId, Guid applicationId, CancellationToken ct);
    void AddEvent(LeaveApplicationEvent entry);
}

public sealed record LeaveAdminFilter(Guid? EmployeeId, Guid? LeaveTypeId, LeaveApplicationStatus? Status,
    DateOnly? From, DateOnly? To, int Offset);

public sealed record LeaveHistoryItem(int Sequence, string Kind, string Status, DateTime OccurredAtUtc, string? Reason);
public sealed record LeaveAdminRow(LeaveApplicationSummary Application, string EmployeeName, string EmployeeNumber);
public sealed record LeaveAdminDetails(LeaveAdminRow Item, LeaveHistoryItem[] History, LeaveApprovalProgress? Approval,
    LeaveApplicationDetails? PrivateDetails, bool CanCancel, byte[] RowVersion, LeaveCalculatedDay[] Days);
public sealed record LeaveAdminOptions(LeaveBalanceEmployeeOption[] Employees, LeaveApplicationTypeOption[] LeaveTypes,
    ApprovalOrganizationDepartment[]? Departments = null, DateOnly? LocalToday = null);
public sealed record ApprovedLeaveCancellationInput([Required] byte[] RowVersion, [Required] string Reason);

public sealed record LeaveDraftInput(Guid LeaveTypeId, Guid? EmployeeId, DateOnly StartDate, DateOnly EndDate,
    LeaveDaySelection[]? Days, string? Reason, byte[]? RowVersion, Guid? ApplicationId = null, bool SelectionGuide = false, bool CtoOnly = false);

public sealed record LeaveApplicationTypeOption(Guid Id, string Name, bool RequiresBalance, bool RequiresAttachment,
    bool AllowFullDay = true, bool AllowHalfDay = true, bool AllowHourly = false);
public sealed record LeaveApplicationOptions(Guid? EmployeeId, LeaveApplicationTypeOption[] LeaveTypes,
    LeaveBalanceEmployeeOption[] Employees, DateOnly LocalToday, ApplicableLeavePolicy[]? ApplicablePolicies = null);
public sealed record ApplicableLeavePolicy(Guid Id, string Name, string? Description, bool IsPaid, bool RequiresBalance,
    bool RequiresAttachment, int MinimumNoticeDays, decimal? MaximumDaysPerRequest, LeavePolicySettings Settings);
public sealed record LeaveApplicationCounts(int Pending, int Approved, int Upcoming);
public sealed record LeaveCalendarDate(Guid EmployeeId, DateOnly WorkDate, decimal Days);
public sealed record LeaveCalendarRow(Guid EmployeeId, string EmployeeName, DateOnly WorkDate, decimal Days);
public sealed record LeaveBalanceOverview(decimal AvailableDays, decimal UsedDays, decimal UtilizationPercent, decimal ExpiringDays,
    DateOnly ExpiringThrough);
public sealed record LeaveOverview(LeaveApplicationCounts Applications, LeaveBalanceOverview? Balances);
public sealed record LeaveApplicationPreview(Guid PeriodId, string PeriodName, decimal TotalDays,
    LeaveCalculatedDay[] Days, bool RequiresAttachment, decimal? AvailableDays = null, bool SelectionGuide = false);
public sealed record LeaveApplicationSummary(Guid Id, Guid EmployeeId, Guid LeaveTypeId, string LeaveTypeName,
    DateOnly StartDate, DateOnly EndDate, decimal TotalDays, string Status);
public sealed record LeaveAttachmentInfo(Guid Id, string FileName, string ContentType, long Length, DateTime UploadedAtUtc);
public sealed record LeaveApplicationDetails(LeaveApplicationSummary Application, Guid PeriodId, string Reason,
    bool HasExplicitDays, LeaveCalculatedDay[] Days, LeaveAttachmentInfo[] Attachments, byte[] RowVersion,
    string? SubmissionError = null, Guid? OriginalApplicationId = null, LeaveHistoryItem[]? History = null, bool IsApplicant = false,
    bool CtoOnly = false);
public sealed record LeaveAttachmentFile(string FileName, string ContentType, byte[] Bytes);
public sealed record LeaveRowVersionInput([Required] byte[] RowVersion);
