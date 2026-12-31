namespace Payroll.Application;

public sealed record PayrollWorkingInterval(DateTimeOffset Start, DateTimeOffset End);
public sealed record PayrollWorkingBreak(DateTimeOffset Start, DateTimeOffset End, bool IsPaid, bool IsSegmentGap);
public sealed record PayrollFlexibleWindow(DateTimeOffset EarliestTimeIn, DateTimeOffset LatestTimeIn,
    DateTimeOffset LatestTimeOut, DateTimeOffset? CoreStart, DateTimeOffset? CoreEnd, int RequiredNetMinutes,
    string BreakRule);
public sealed record PayrollCaptureWindow(DateTimeOffset CaptureStart, DateTimeOffset CaptureEnd,
    bool GraceEnabled, int GraceMinutes, bool StartFromGrace, int PreCaptureMinutes, int PostCaptureMinutes,
    DateTimeOffset? GraceUntil);
public sealed record PayrollNightDifferentialWindow(string Kind, DateTimeOffset Start, DateTimeOffset End);

/// <summary>Read-only published schedule facts for future working-hours and night-differential configuration.</summary>
public sealed record PayrollWorkingHoursDay(
    Guid EmployeeId, DateOnly WorkDate, string Status, string? HolidayName, string? ShiftCode, string? ShiftName,
    string? ShiftType, string? SchedulingMode, int? ShiftVersion, bool IsPublished, bool IsOvernight,
    string? TimeZoneId, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int ExpectedMinutes,
    int BreakMinutes, int UnpaidBreakMinutes, PayrollWorkingBreak[] Breaks,
    PayrollWorkingInterval[] WorkingIntervals, PayrollFlexibleWindow? FlexibleWindow,
    PayrollCaptureWindow? CaptureWindow, PayrollNightDifferentialWindow[] NightDifferentialWindows,
    string? CalendarRevision);

public sealed record PayrollCompensationSchedule(Guid CompanyId, Guid EmployeeId, DateOnly From, DateOnly To,
    PayrollWorkingHoursDay[] Days);

public interface IPayrollCompensationScheduleReader
{
    Task<PayrollCompensationSchedule> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to,
        CancellationToken ct);
}
