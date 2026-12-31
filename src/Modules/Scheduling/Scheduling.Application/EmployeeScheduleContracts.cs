using System.ComponentModel.DataAnnotations;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed record EmployeeScheduleChoice(Guid Id, string Name, string Number, Guid? DepartmentId);
public sealed record ScheduleDepartment(Guid Id, string Name);
public sealed record SchedulePatternChoice(Guid RevisionId, string Name, int Version, int? CycleLength = null, int? Kind = null);
public sealed record ScheduleAdminOptions(EmployeeScheduleChoice[] Employees, ScheduleDepartment[] Departments,
    SchedulePatternChoice[] Patterns, DateOnly LocalToday, ShiftDetails[]? Shifts = null);
public sealed record AssignmentTargetInput(Guid[]? EmployeeIds, Guid? DepartmentId, string? Search = null);
public sealed record ScheduleAssignmentInput([Required] Guid[] EmployeeIds, Guid PatternVersionId,
    DateOnly CycleAnchorDate, DateOnly EffectiveFrom, DateOnly? EffectiveTo, byte[]? RowVersion,
    string? Name = null, ScheduleAssignmentType AssignmentType = ScheduleAssignmentType.Template,
    Guid? ShiftRevisionId = null, int[]? WorkingDays = null, int? RotationStartPosition = null,
    string? Remarks = null, Guid? TemplateRevisionId = null, bool ReplaceConflicts = false,
    Guid? OperationId = null, Guid? AssignmentId = null);
public sealed record AssignmentDetails(Guid Id, Guid EmployeeId, Guid PatternVersionId, DateOnly CycleAnchorDate,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, byte[] RowVersion, string Name = "",
    ScheduleAssignmentType AssignmentType = ScheduleAssignmentType.Template, Guid? ShiftRevisionId = null,
    int[]? WorkingDays = null, int? RotationStartPosition = null, string? Remarks = null,
    DateTime CreatedAtUtc = default, int? DurationDays = null);

public enum ScheduleAssignmentConflictType
{
    DuplicateAssignment = 1, OverlappingAssignment = 2, PublishedScheduleConflict = 3,
    HistoricalScheduleConflict = 4, OvernightConflict = 5, ApprovedLeave = 6, ExistingOvertime = 7,
    ResolutionError = 8
}

public sealed record AssignmentPreviewDay(Guid EmployeeId, DateOnly WorkDate, bool IsRest, string? ShiftName,
    Guid? ShiftRevisionId, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int ExpectedMinutes, string? TimeZoneId,
    string? LineName = null, string? Location = null, bool IsTimeOverridden = false,
    ResolvedBreak[]? Breaks = null, IReadOnlyList<ShiftInterval>? WorkingIntervals = null,
    string? ShiftCode = null, ShiftType? ShiftType = null, SchedulingMode? SchedulingMode = null,
    int? ShiftVersion = null, bool IsOvernight = false, ResolvedFlexibleWindow? FlexibleWindow = null,
    GracePeriodPreview? GracePeriodPreview = null,
    IReadOnlyList<ResolvedNightDifferentialWindow>? ResolvedNightDifferentialWindows = null);
public sealed record ScheduleAssignmentConflict(ScheduleAssignmentConflictType Type, Guid? EmployeeId, DateOnly? WorkDate,
    string Message, Guid? ReferenceId = null, bool CanReplace = false);
public sealed record ScheduleReconciliationItem(string RecordType, Guid RecordId, Guid EmployeeId, DateOnly WorkDate,
    string Status, string Message, DateOnly? StartDate = null, DateOnly? EndDate = null);
public sealed record ScheduleAssignmentPreview(DateOnly EffectiveFrom, DateOnly? EffectiveTo, int? DurationDays,
    int WorkingDays, int RestDays, int TotalExpectedMinutes, AssignmentPreviewDay[] Days,
    ScheduleAssignmentConflict[] Conflicts, bool CanSave, bool RequiresReplacement, bool RequiresAcknowledgement,
    ScheduleReconciliationItem[]? Reconciliation = null, bool RequiresReconciliation = false);

public sealed record SchedulePublishInput([Required] Guid[] EmployeeIds, DateOnly From, DateOnly To,
    bool ReplaceConflicts = false, Guid? OperationId = null, bool AcknowledgeReconciliation = false);
public sealed record ScheduleDayView(Guid EmployeeId, DateOnly WorkDate, ScheduleDayStatus Status,
    bool IsPublished, Guid? RevisionId, int? Revision, Guid? PatternVersionId, Guid? ShiftRevisionId, string? ShiftName,
    string? TimeZoneId, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int ExpectedMinutes, IReadOnlyList<ResolvedBreak> Breaks,
    IReadOnlyList<ShiftInterval>? WorkingIntervals = null, string? CalendarRevision = null,
    string? HolidayName = null, bool IsLegacy = false, ShiftOvertimeInput? ShiftOvertime = null,
    ShiftNightDifferentialInput[]? NightDifferential = null, string? ShiftCode = null,
    ShiftType? ShiftType = null, SchedulingMode? SchedulingMode = null, int? ShiftVersion = null,
    bool IsOvernight = false, ResolvedFlexibleWindow? FlexibleWindow = null,
    GracePeriodPreview? GracePeriodPreview = null,
    ResolvedNightDifferentialWindow[]? ResolvedNightDifferentialWindows = null, bool? IsCurrent = null);
public sealed record SchedulePublication(ScheduleDayView[] Days, string[] Errors, int Created,
    ScheduleReconciliationItem[]? Reconciliation = null, bool RequiresReconciliation = false);

/// <summary>Read-only published schedule access for consumers that already authorized their source operation.</summary>
public interface IEmployeeScheduleCalendar
{
    Task<ScheduleDayView[]> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct);
    Task<ScheduleDayView[]> ReadPublishedAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct);
}

public sealed record ScheduleOvertimeConflict(Guid RequestId, Guid EmployeeId, DateOnly WorkDate,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? State = null, string? Reason = null);
public interface IScheduleOvertimeCheck
{
    Task<ScheduleOvertimeConflict[]> OpenAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to, CancellationToken ct);
}
public sealed class NullScheduleOvertimeCheck : IScheduleOvertimeCheck
{
    public Task<ScheduleOvertimeConflict[]> OpenAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to, CancellationToken ct) =>
        Task.FromResult<ScheduleOvertimeConflict[]>([]);
}

public partial interface ISchedulingStore
{
    Task<SchedulePattern[]> PatternRevisionsAsync(Guid companyId, Guid[] ids, CancellationToken ct);
    Task<EmployeeScheduleAssignment[]> AssignmentsAsync(Guid companyId, Guid[] employees, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<EmployeeScheduleAssignment[]> AssignmentsForUpdateAsync(Guid companyId, Guid[] employees, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<EmployeeScheduleAssignment?> AssignmentAsync(Guid companyId, Guid id, CancellationToken ct);
    void Add(EmployeeScheduleAssignment assignment);
    void Remove(EmployeeScheduleAssignment assignment);
    Task<EmployeeScheduleDay[]> PublishedAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to, CancellationToken ct);
    Task<EmployeeScheduleDay[]> PublishedHistoryAsync(Guid companyId, Guid employeeId, DateOnly date, CancellationToken ct);
    Task<EmployeeScheduleDay[]> PublishedForUpdateAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to, CancellationToken ct);
    void Add(EmployeeScheduleDay day);
    Task<SchedulingOperation?> OperationAsync(Guid companyId, Guid operationId, CancellationToken ct);
    void Add(SchedulingOperation operation);
}
