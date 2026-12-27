using Leave.Application;
using Leave.Domain;
using Leave.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;

namespace Leave.Infrastructure;

internal sealed class LeaveCalendarProvider(LeaveDbContext db, ILeaveOrganizationDirectory organization,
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
        var workweek = await db.CompanyWorkweeks.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CompanyId == companyId, ct);
        if (workweek is null)
            throw new InvalidOperationException("Working calendar coverage is missing for this company.");
        var holidays = await db.LeaveHolidays.AsNoTracking().Where(x => x.CompanyId == companyId)
            .Select(x => x.Date).ToArrayAsync(ct);
        return LeaveCalendar.Create(workweek, holidays, clockInfo.TimeZoneId, clockInfo.LocalToday);
    }
}
