using System.ComponentModel.DataAnnotations;
using Leave.Domain;

namespace Leave.Application;

public static class LeavePermissions
{
    public const string PoliciesRead = "leave.policies.read";
    public const string PoliciesManage = "leave.policies.manage";
    public const string CalendarRead = "leave.calendar.read";
    public const string CalendarManage = "leave.calendar.manage";
    public const string BalancesRead = "leave.balances.read";
    public const string BalancesManage = "leave.balances.manage";
    public const string ApplicationsRead = "leave.applications.read";
    public const string ApplicationsManage = "leave.applications.manage";
    public const string ApplyForOthers = "leave.applications.apply-for-others";
    public const string ApplicationsCancel = "leave.applications.cancel";
    public const string AdministrationRead = "leave.administration.read";
    public const string AdministrationSensitive = "leave.administration.sensitive";
    public const string AdministrationCancel = "leave.administration.cancel";
}

public static class LeaveWriteResources
{
    public const string Policies = "Policies";
    public const string Calendar = "Calendar";
    public const string Balances = "Balances";
}

public sealed record LeaveActor(Guid CompanyId, Guid UserId, Guid? EmployeeId = null, bool CanApplyForOthers = false,
    bool CanViewSensitiveLeave = false, bool CanCancelApprovedLeave = false, bool CanManageBalances = false);

public interface ILeaveAccess
{
    LeaveActor RequireCompany(string permission, bool write);
}

public sealed record LeaveClock(string TimeZoneId, DateOnly LocalToday);

public interface ILeaveCalendarProvider
{
    Task<LeaveClock> GetClockAsync(Guid companyId, CancellationToken ct);
    Task<LeaveCalendar> GetCalendarAsync(Guid companyId, CancellationToken ct);
    Task<LeaveCalendar> GetCalendarAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct);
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

}

public interface ILeaveBalanceRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);

    Task<LeavePeriod[]> ListPeriodsAsync(Guid companyId, Guid? leaveTypeId, CancellationToken ct);
    Task<LeavePeriod?> GetPeriodAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> PeriodOverlapsAsync(Guid companyId, Guid leaveTypeId, DateOnly startDate, DateOnly endDate, Guid? exceptId, CancellationToken ct);
    Task<bool> PeriodHasAccountsAsync(Guid companyId, Guid leavePeriodId, CancellationToken ct);
    void AddPeriod(LeavePeriod period);
    void RemovePeriod(LeavePeriod period);

    Task<LeaveAccount?> GetAccountAsync(Guid companyId, Guid employeeId, Guid leaveTypeId, Guid leavePeriodId,
        bool track, CancellationToken ct);
    Task<LeaveAccount[]> ListAccountsAsync(Guid companyId, Guid? employeeId, Guid? leaveTypeId, Guid? leavePeriodId,
        CancellationToken ct);
    void AddAccount(LeaveAccount account);

    Task<LeaveLedgerEntry?> FindEntryByKeyAsync(Guid companyId, string idempotencyKey, CancellationToken ct);
    Task<bool> HasExpiredOvertimeCreditAsync(Guid company, Guid employee, Guid leaveType, Guid period, DateOnly date, CancellationToken ct);
    Task<LeaveLedgerEntry[]> ListEntriesAsync(Guid companyId, Guid? employeeId, Guid? leaveTypeId,
        Guid? leavePeriodId, int take, CancellationToken ct);
    Task<LeaveLedgerEntry[]> BalanceEntriesAsync(Guid companyId, Guid[] employeeIds, Guid? leaveTypeId,
        Guid? leavePeriodId, CancellationToken ct);
    void AddEntry(LeaveLedgerEntry entry);
}

public sealed record LeaveEmploymentTypeOption(Guid Id, string Code, string Name, bool IsActive);
public sealed record LeaveTypeEligibilityResponse(Guid EmploymentTypeId, bool IsEligible);

public sealed record LeaveTypeResponse(Guid Id, string Code, string Name, string? Description, bool IsPaid,
    bool RequiresBalance, bool RequiresAttachment, int MinimumNoticeDays, decimal? MaximumDaysPerRequest,
    bool DefaultEligible, bool IsActive, LeaveTypeEligibilityResponse[] Eligibility,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion, LeavePolicySettings? Settings = null);

public sealed record LeaveTypeEligibilityInput(Guid EmploymentTypeId, bool IsEligible);

public sealed record LeaveTypeInput([Required] string Code, [Required] string Name, string? Description,
    bool IsPaid, bool RequiresBalance, bool RequiresAttachment, int MinimumNoticeDays,
    decimal? MaximumDaysPerRequest, [Required] bool? DefaultEligible, bool IsActive,
    LeaveTypeEligibilityInput[]? Eligibility, byte[]? RowVersion, LeavePolicySettings? Settings = null);

public sealed record LeaveTypeStatusInput([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record LeavePolicyOptions(LeaveEmploymentTypeOption[] EmploymentTypes, DateOnly LocalToday, string TimeZoneId,
    string[]? JobClassifications = null);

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

public sealed record LeavePeriodInput([Required] Guid? LeaveTypeId, [Required] string Name,
    [Required] DateOnly? StartDate, [Required] DateOnly? EndDate, byte[]? RowVersion);

public sealed record LeavePeriodResponse(Guid Id, Guid LeaveTypeId, string LeaveTypeCode, string LeaveTypeName,
    string Name, DateOnly StartDate, DateOnly EndDate, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record LeaveGrantInput([Required] Guid? EmployeeId, [Required] Guid? LeaveTypeId,
    [Required] Guid? LeavePeriodId, decimal Days, [Required] string Reason, [Required] string IdempotencyKey);

public sealed record LeaveAdjustmentInput([Required] Guid? EmployeeId, [Required] Guid? LeaveTypeId,
    [Required] Guid? LeavePeriodId, decimal Days, [Required] string Reason, [Required] string IdempotencyKey);

public sealed record LeaveBalanceEmployeeOption(Guid Id, string EmployeeNumber, string Name);

public sealed record LeaveBalanceTypeOption(Guid Id, string Code, string Name, bool RequiresBalance, bool IsActive);

public sealed record LeaveBalanceOptions(LeaveBalanceEmployeeOption[] Employees, LeaveBalanceTypeOption[] LeaveTypes,
    LeavePeriodResponse[] Periods);

public sealed record LeaveBalanceResponse(Guid EmployeeId, string EmployeeNumber, string EmployeeName,
    Guid LeaveTypeId, string LeaveTypeCode, string LeaveTypeName, Guid LeavePeriodId, string LeavePeriodName,
    DateOnly PeriodStartDate, DateOnly PeriodEndDate, decimal GrantedDays, decimal AdjustedDays,
    decimal ReservedDays, decimal ConsumedDays, decimal AvailableDays, DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc, byte[] RowVersion, decimal ExpiredDays = 0, DateOnly? NextExpiry = null,
    decimal NextExpiringDays = 0, decimal CtoAvailableDays = 0);

public sealed record LeaveLedgerEntryResponse(Guid Id, Guid EmployeeId, Guid LeaveTypeId, Guid LeavePeriodId,
    string EntryType, decimal GrantedDelta, decimal AdjustedDelta, decimal ReservedDelta, decimal ConsumedDelta,
    string? Reason, string? IdempotencyKey, DateTime CreatedAtUtc, Guid? OvertimeSourceId = null, DateOnly? ExpiresOn = null);

public sealed record LeaveBalanceMutationResponse(LeaveBalanceResponse Account, LeaveLedgerEntryResponse Entry,
    bool Replayed);
