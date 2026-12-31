using Leave.Application;
using Leave.Domain;
using Organization.Application.Interfaces;
using Scheduling.Application;
using Scheduling.Domain;

namespace Leave.Infrastructure;

internal sealed class LeaveCalendarProvider(ICompanyCalendarConfiguration configuration, IEmployeeScheduleCalendar employeeSchedules,
    ILeaveOrganizationDirectory organization,
    TimeProvider clock) : ILeaveCalendarProvider
{
    public async Task<LeaveClock> GetClockAsync(Guid companyId, CancellationToken ct)
    {
        var timeZoneId = await organization.TimeZoneAsync(companyId, ct);
        TimeZoneInfo zone;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new InvalidOperationException("The company time zone is not valid.", error);
        }
        var localToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        return new LeaveClock(timeZoneId, localToday);
    }

    public async Task<LeaveCalendar> GetCalendarAsync(Guid companyId, CancellationToken ct)
    {
        var clockInfo = await GetClockAsync(companyId, ct);
        var calendar = await configuration.ReadAsync(companyId, ct);
        if (calendar.Workweek is null)
            throw new InvalidOperationException("Working calendar coverage is missing for this company.");
        var days = calendar.Workweek.Days;
        var legacy = new CompanyWorkweek { CompanyId = companyId, Monday = days.Monday, Tuesday = days.Tuesday,
            Wednesday = days.Wednesday, Thursday = days.Thursday, Friday = days.Friday, Saturday = days.Saturday, Sunday = days.Sunday };
        return LeaveCalendar.Create(legacy, calendar.Holidays.Select(holiday => holiday.Date), clockInfo.TimeZoneId, clockInfo.LocalToday);
    }

    public async Task<LeaveCalendar> GetCalendarAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var clockInfo = await GetClockAsync(companyId, ct);
        var schedule = await employeeSchedules.ReadAsync(companyId, employeeId, from, to, ct);
        return LeaveCalendar.FromSchedule(schedule.Select(day => new LeaveScheduledDay(day.WorkDate,
            day.Status == ScheduleDayStatus.Working, day.Status == ScheduleDayStatus.Holiday,
            day.Status == ScheduleDayStatus.Missing, day.IsLegacy, day.CalendarRevision, day.TimeZoneId,
            (day.WorkingIntervals ?? []).Select(interval => new LeaveCoveredInterval(interval.Start, interval.End)).ToArray(),
            day.ExpectedMinutes)),
            clockInfo.TimeZoneId, clockInfo.LocalToday);
    }
}
