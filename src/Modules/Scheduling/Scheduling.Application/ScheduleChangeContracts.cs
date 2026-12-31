using Scheduling.Domain;

namespace Scheduling.Application;

public sealed record ScheduleChangeInput(Guid? EmployeeId, DateOnly WorkDate, Guid OriginalRevisionId, Guid? ShiftRevisionId,
    bool IsRest, string Reason, byte[]? RowVersion, bool AuthorizeHolidayWork = false,
    bool AcknowledgeReconciliation = false, ScheduleChangeLine[]? Lines = null, ScheduleChangeEvidenceInput[]? Evidence = null);
public sealed record ScheduleChangeEvidenceInput(Guid DocumentId, Guid VersionId);
public interface IScheduleChangeEvidence
{
    Task<ScheduleChangeEvidence[]> ListAsync(Guid employee, bool self, CancellationToken ct);
}
public sealed class EmptyScheduleChangeEvidence : IScheduleChangeEvidence
{
    public Task<ScheduleChangeEvidence[]> ListAsync(Guid employee, bool self, CancellationToken ct) =>
        Task.FromResult<ScheduleChangeEvidence[]>([]);
}
public sealed record ScheduleChangeOptions(Guid? EmployeeId, DateOnly LocalToday, EmployeeScheduleChoice[] Employees, ShiftDetails[] Shifts);
public sealed record ScheduleChangeView(Guid Id, Guid EmployeeId, DateOnly WorkDate, Guid OriginalRevisionId,
    Guid? ProposedShiftRevisionId, string Reason, string ApprovalStatus, string ApplicationStatus,
    Guid? ApprovalRequestId, Guid? AppliedRevisionId, string? Conflict, byte[] RowVersion, bool CanCancel,
    ScheduleChangeLine[]? Lines = null);
public sealed record ScheduleChangeDetail(ScheduleChangeView Application, ScheduleChangeEvent[] History,
    ScheduleChangeEvidence[]? Evidence = null);
public sealed record ScheduleChangePreviewLine(ScheduleDayView Original, ScheduleDayView Proposed, string? Remarks);
public sealed record ScheduleChangePreview(ScheduleDayView Original, ScheduleDayView Proposed,
    ScheduleReconciliationItem[]? Reconciliation = null, bool RequiresReconciliation = false, ScheduleChangePreviewLine[]? Lines = null);
public sealed record ScheduleChangeVersion(byte[] RowVersion);
public sealed record ScheduleChangeResolution(byte[] RowVersion, string Reason);

public interface IScheduleChangeLeaveCheck
{
    Task<bool> HasLeaveAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct);
    Task<LeaveScheduleConflictDay[]> DaysAsync(Guid company, Guid[] employees, DateOnly from, DateOnly to, CancellationToken ct);
}

public sealed record LeaveScheduleConflictDay(Guid EmployeeId, DateOnly Date, Guid? ApplicationId = null,
    string? Status = null, DateOnly? StartDate = null, DateOnly? EndDate = null);

public interface IScheduleChangeBackgroundCompany
{
    IDisposable Enter(Guid companyId);
}

public partial interface ISchedulingStore
{
    Task<ScheduleChangeApplication?> ChangeAsync(Guid company, Guid application, bool track, CancellationToken ct);
    Task<ScheduleChangeApplication[]> ChangesAsync(Guid company, Guid? employee, Guid? author, bool all, CancellationToken ct);
    Task<ScheduleChangeApplication[]> ActiveChangesAsync(Guid company, Guid employee, Guid exceptId, CancellationToken ct);
    Task<ScheduleChangeEvent[]> HistoryAsync(Guid company, Guid application, CancellationToken ct);
    Task<(Guid Company, Guid Application)[]> DueChangesAsync(DateTime utc, CancellationToken ct);
    Task<ScheduleChangeReceipt?> ReceiptAsync(Guid company, Guid eventId, CancellationToken ct);
    Task<EmployeeScheduleDay?> PublishedForUpdateAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct);
    void Add(ScheduleChangeApplication application);
    void Add(ScheduleChangeEvent history);
    void Add(ScheduleChangeReceipt receipt);
}

public sealed class ScheduleChangeConflictException(string message) : InvalidOperationException(message);
