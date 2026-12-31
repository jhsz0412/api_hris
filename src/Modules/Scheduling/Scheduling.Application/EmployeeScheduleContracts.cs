using System.ComponentModel.DataAnnotations;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed record EmployeeScheduleChoice(Guid Id, string Name, string Number, Guid? DepartmentId);
public sealed record ScheduleDepartment(Guid Id, string Name);
public sealed record SchedulePatternChoice(Guid RevisionId, string Name, int Version);
public sealed record ScheduleAdminOptions(EmployeeScheduleChoice[] Employees, ScheduleDepartment[] Departments,
    SchedulePatternChoice[] Patterns, DateOnly LocalToday);
public sealed record AssignmentTargetInput(Guid[]? EmployeeIds, Guid? DepartmentId);
public sealed record ScheduleAssignmentInput([Required] Guid[] EmployeeIds, Guid PatternVersionId,
    DateOnly CycleAnchorDate, DateOnly EffectiveFrom, DateOnly? EffectiveTo, byte[]? RowVersion);
public sealed record AssignmentDetails(Guid Id, Guid EmployeeId, Guid PatternVersionId, DateOnly CycleAnchorDate,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, byte[] RowVersion);
public sealed record SchedulePublishInput([Required] Guid[] EmployeeIds, DateOnly From, DateOnly To);
public sealed record ScheduleDayView(Guid EmployeeId, DateOnly WorkDate, ScheduleDayStatus Status,
    bool IsPublished, Guid? RevisionId, int? Revision, Guid? PatternVersionId, Guid? ShiftRevisionId, string? ShiftName,
    string? TimeZoneId, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int ExpectedMinutes, IReadOnlyList<ResolvedBreak> Breaks,
    IReadOnlyList<ShiftInterval>? WorkingIntervals = null, string? CalendarRevision = null,
    string? HolidayName = null, bool IsLegacy = false, ShiftOvertimeInput? ShiftOvertime = null,
    ShiftNightDifferentialInput[]? NightDifferential = null);
public sealed record SchedulePublication(ScheduleDayView[] Days, string[] Errors, int Created);

/// <summary>Read-only published schedule access for consumers that already authorized their source operation.</summary>
public interface IEmployeeScheduleCalendar
{
    Task<ScheduleDayView[]> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct);
    Task<ScheduleDayView[]> ReadPublishedAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct);
}

public partial interface ISchedulingStore
{
    Task<SchedulePattern[]> PatternRevisionsAsync(Guid companyId, Guid[] ids, CancellationToken ct);
    Task<EmployeeScheduleAssignment[]> AssignmentsAsync(Guid companyId, Guid[] employees, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<EmployeeScheduleAssignment?> AssignmentAsync(Guid companyId, Guid id, CancellationToken ct);
    void Add(EmployeeScheduleAssignment assignment);
    Task<EmployeeScheduleDay[]> PublishedAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to, CancellationToken ct);
    void Add(EmployeeScheduleDay day);
}
