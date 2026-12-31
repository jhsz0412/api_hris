using System.Text.Json;
using Approvals.Application;
using Timekeeping.Domain;

namespace Timekeeping.Application;

public static class AttendanceApplicationPermissions
{
    public const string Read = "timekeeping.applications.read";
    public const string Mine = "timekeeping.applications.mine";
    public const string Manage = "timekeeping.applications.manage";
    public const string Review = "timekeeping.applications.review";
}

public interface IAttendanceApplicationAccess
{
    TimekeepingActor Require(string permission, bool write);
}

public sealed record AttendanceEvidence(Guid DocumentId, Guid VersionId, string Name);
public sealed record AttendanceEvidenceInput(Guid DocumentId, Guid VersionId);

public interface IAttendanceEvidence
{
    Task<AttendanceEvidence[]> ListAsync(Guid employeeId, bool self, CancellationToken ct);
}

public sealed record AttendanceApplicationInput(AttendanceApplicationType Type, Guid? EmployeeId, DateOnly From,
    DateOnly To, string Reason, string? Remarks, int? Version, AttendanceEvidenceInput[]? Evidence = null,
    JsonElement? Details = null);
public sealed record AttendanceApplicationFilter(AttendanceApplicationType? Type, AttendanceApplicationStatus? Status,
    Guid? EmployeeId, Guid? DepartmentId, DateOnly? From, DateOnly? To, int Offset = 0);
public sealed record AttendanceApplicant(Guid Id, string Number, string Name, Guid? DepartmentId);
public sealed record AttendanceDepartment(Guid Id, string Name);
public sealed record AttendanceApplicationOptions(Guid? OwnEmployeeId, DateOnly LocalToday,
    AttendanceApplicant[] Employees, AttendanceApplicationType[] Enabled, Dictionary<AttendanceApplicationType, string[]> Categories,
    AttendanceDepartment[] Departments);
public sealed record AttendanceApplicationRow(Guid Id, string Number, Guid EmployeeId, Guid? DepartmentId,
    DateOnly ApplicationDate, AttendanceApplicationType Type, DateOnly From, DateOnly To, string Status);
public sealed record AttendanceApplicationView(AttendanceApplicationRow Item, string Reason, string? Remarks, int Version,
    AttendanceEvidence[] Evidence, JsonElement? Details, JsonElement? SubmittedSnapshot, string? RoutingError,
    AttendanceApplicationEvent[] History, ApprovalConsumerStatus? Approval);
public sealed record AttendanceApplicationAction(int Version, AttendanceApplicationStatus? Target = null, string? Reason = null);
public sealed record AttendanceCalendarDay(DateOnly WorkDate, int ApprovedCount);
public sealed record AttendanceOverview(int PendingCount, int ApprovedCount, AttendanceCalendarDay[] Days);
public sealed record EmployeeAttendanceHistory(int OutstandingCount, AttendanceApplicationRow[] Applications);

public interface IAttendanceTypeRules
{
    AttendanceApplicationType Type { get; }
    Task<object> PreviewAsync(AttendanceApplication application, CancellationToken ct);
}

public interface IAttendanceApplicationStore
{
    Task<T> WriteAsync<T>(Guid company, Func<Task<T>> action, CancellationToken ct);
    Task<AttendanceApplication?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<AttendanceApplication[]> ListAsync(Guid company, Guid[] employees, AttendanceApplicationFilter filter, CancellationToken ct);
    Task<AttendanceOverview> OverviewAsync(Guid company, Guid[] employees, AttendanceApplicationFilter filter, CancellationToken ct);
    Task<int> OutstandingAsync(Guid company, Guid employee, CancellationToken ct);
    Task<bool> HasWorkConflictAsync(Guid company, Guid employee, DateOnly date, ExpectedWorkInterval? interval,
        bool overtimeFiling, CancellationToken ct);
    Task<bool> HasConflictAsync(AttendanceApplication application, ExpectedWorkInterval[] windows, CancellationToken ct);
    Task<AttendanceApplicationEvent[]> HistoryAsync(Guid company, Guid id, CancellationToken ct);
    Task<AttendanceApprovalReceipt?> ReceiptAsync(Guid company, Guid eventId, CancellationToken ct);
    Task<(Guid Company, Guid Application)[]> DueAsync(DateTime utc, CancellationToken ct);
    void Add(AttendanceApplication application);
    void Add(AttendanceApplicationEvent entry);
    void Add(AttendanceApprovalReceipt receipt);
    void Add(AttendanceAuthorization authorization);
}
