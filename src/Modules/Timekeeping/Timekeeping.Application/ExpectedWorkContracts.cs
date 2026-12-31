namespace Timekeeping.Application;

public enum ExpectedWorkStatus { Missing = 0, Working = 1, Rest = 2, Holiday = 3 }

public sealed class ExpectedWorkQuery
{
    public Guid? EmployeeId { get; init; }
    public DateOnly FromDate { get; init; }
    public DateOnly ToDate { get; init; }

    public void Validate()
    {
        if (FromDate == default || ToDate == default)
            throw new ArgumentException("Select expected-work from and to dates.");
        if (ToDate < FromDate)
            throw new ArgumentException("From date cannot be after to date.");
        if (ToDate.DayNumber - FromDate.DayNumber >= 93)
            throw new ArgumentException("Select an expected-work date range of 1 to 93 days.");
    }
}

public sealed record ExpectedWorkInterval(DateTimeOffset Start, DateTimeOffset End);
public sealed record ExpectedWorkBreak(DateTimeOffset Start, DateTimeOffset End, bool IsPaid, bool IsSegmentGap);
public sealed record ExpectedWorkFlexibleWindow(DateTimeOffset EarliestTimeIn, DateTimeOffset LatestTimeIn,
    DateTimeOffset LatestTimeOut, DateTimeOffset? CoreStart, DateTimeOffset? CoreEnd, int RequiredNetMinutes,
    string BreakRule);
public sealed record ExpectedWorkCaptureWindow(DateTimeOffset CaptureStart, DateTimeOffset CaptureEnd,
    bool GraceEnabled, int GraceMinutes, bool StartFromGrace, int PreCaptureMinutes, int PostCaptureMinutes,
    DateTimeOffset? GraceUntil);
public sealed record ExpectedWorkNightDifferential(string Kind, DateTimeOffset Start, DateTimeOffset End);

/// <summary>Published expected work for one company employment and date range.</summary>
public sealed record ExpectedWorkDay(
    Guid EmployeeId, DateOnly WorkDate, ExpectedWorkStatus Status, bool IsPublished, Guid? RevisionId,
    string? ShiftCode, string? ShiftName, string? ShiftType, string? SchedulingMode, int? ShiftVersion,
    bool IsOvernight, string? TimeZoneId, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int ExpectedMinutes,
    ExpectedWorkBreak[] Breaks, ExpectedWorkInterval[] WorkingIntervals, ExpectedWorkFlexibleWindow? FlexibleWindow,
    ExpectedWorkCaptureWindow? CaptureWindow, ExpectedWorkNightDifferential[] NightDifferentialWindows,
    string? HolidayName, string? CalendarRevision);

public sealed record ExpectedWorkResponse(Guid CompanyId, string TimeZoneId, ExpectedWorkDay[] Days);

public interface IExpectedWorkSource
{
    Task<ExpectedWorkDay[]> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct);
}
