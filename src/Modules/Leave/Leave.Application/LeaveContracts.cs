using System.ComponentModel.DataAnnotations;
using Leave.Domain;

namespace Leave.Application;

public static class LeavePermissions
{
    public const string PoliciesRead = "leave.policies.read";
    public const string PoliciesManage = "leave.policies.manage";
    public const string CalendarRead = "leave.calendar.read";
    public const string CalendarManage = "leave.calendar.manage";
}

public static class LeaveWriteResources
{
    public const string Policies = "Policies";
    public const string Calendar = "Calendar";
}

public sealed record LeaveActor(Guid CompanyId, Guid UserId);

public interface ILeaveAccess
{
    LeaveActor RequireCompany(string permission, bool write);
}

public sealed record LeaveClock(string TimeZoneId, DateOnly LocalToday);

public interface ILeaveCalendarProvider
{
    Task<LeaveClock> GetClockAsync(Guid companyId, CancellationToken ct);
    Task<LeaveCalendar> GetCalendarAsync(Guid companyId, CancellationToken ct);
}

public interface ILeavePolicyRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);

    Task<LeaveType[]> ListTypesAsync(Guid companyId, CancellationToken ct);
    Task<LeaveType?> GetTypeAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> CodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct);
    void AddType(LeaveType leaveType);
    void AddEligibility(LeaveTypeEligibility eligibility);
    void RemoveEligibility(LeaveTypeEligibility eligibility);

    Task<CompanyWorkweek?> GetWorkweekAsync(Guid companyId, bool track, CancellationToken ct);
    void AddWorkweek(CompanyWorkweek workweek);
    Task<LeaveHoliday[]> HolidaysAsync(Guid companyId, CancellationToken ct);
    Task<LeaveHoliday?> GetHolidayAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> HolidayDateExistsAsync(Guid companyId, DateOnly date, Guid? exceptId, CancellationToken ct);
    void AddHoliday(LeaveHoliday holiday);
    void RemoveHoliday(LeaveHoliday holiday);
}

public sealed record LeaveEmploymentTypeOption(Guid Id, string Code, string Name, bool IsActive);
public sealed record LeaveTypeEligibilityResponse(Guid EmploymentTypeId, bool IsEligible);

public sealed record LeaveTypeResponse(Guid Id, string Code, string Name, string? Description, bool IsPaid,
    bool RequiresBalance, bool RequiresAttachment, int MinimumNoticeDays, decimal? MaximumDaysPerRequest,
    bool DefaultEligible, bool IsActive, LeaveTypeEligibilityResponse[] Eligibility,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record LeaveTypeEligibilityInput(Guid EmploymentTypeId, bool IsEligible);

public sealed record LeaveTypeInput([Required] string Code, [Required] string Name, string? Description,
    bool IsPaid, bool RequiresBalance, bool RequiresAttachment, int MinimumNoticeDays,
    decimal? MaximumDaysPerRequest, bool DefaultEligible, bool IsActive,
    LeaveTypeEligibilityInput[]? Eligibility, byte[]? RowVersion);

public sealed record LeaveTypeStatusInput([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record LeavePolicyOptions(LeaveEmploymentTypeOption[] EmploymentTypes, DateOnly LocalToday, string TimeZoneId);

public sealed record LeavePreviewInput(DateOnly StartDate, DateOnly EndDate, LeaveDaySelection[]? Days,
    Guid? EmploymentTypeId);

public sealed record LeavePreviewResult(Guid LeaveTypeId, DateOnly StartDate, DateOnly EndDate, decimal TotalDays,
    LeaveCalculatedDay[] Days, string TimeZoneId, DateOnly LocalToday, DateOnly EarliestStartDate,
    int MinimumNoticeDays, decimal? MaximumDaysPerRequest, int WorkingDaysInRange, DateOnly[] HolidaysInRange,
    Guid? EmploymentTypeId, bool? IsEligibleForEmploymentType);

public sealed record LeaveWorkweekResponse(bool Monday, bool Tuesday, bool Wednesday, bool Thursday, bool Friday,
    bool Saturday, bool Sunday, byte[] RowVersion);

public sealed record LeaveWorkweekInput(bool Monday, bool Tuesday, bool Wednesday, bool Thursday, bool Friday,
    bool Saturday, bool Sunday, byte[]? RowVersion);

public sealed record LeaveHolidayResponse(Guid Id, DateOnly Date, string Name, DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record LeaveHolidayInput([Required] DateOnly? Date, [Required] string Name, byte[]? RowVersion);

public sealed record LeaveCalendarResponse(LeaveWorkweekResponse? Workweek, LeaveHolidayResponse[] Holidays,
    string TimeZoneId, DateOnly LocalToday);
