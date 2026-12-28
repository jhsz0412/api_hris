using Scheduling.Application;

namespace Leave.Application;

// Keep the existing Leave calendar API and permissions while Scheduling owns the data.
public sealed class LeaveCalendarService(ILeaveAccess access, ICompanyCalendarConfiguration configuration,
    ILeaveCalendarProvider calendars)
{
    public async Task<LeaveCalendarResponse> GetAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.CalendarRead, write: false);
        var clock = await calendars.GetClockAsync(actor.CompanyId, ct);
        var calendar = await configuration.ReadAsync(actor.CompanyId, ct);
        return new(calendar.Workweek is null ? null : ToResponse(calendar.Workweek), calendar.Holidays.Select(ToResponse).ToArray(),
            clock.TimeZoneId, clock.LocalToday);
    }

    public async Task<LeaveWorkweekResponse> SaveWorkweekAsync(LeaveWorkweekInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.CalendarManage, write: true);
        return ToResponse(await configuration.SaveWorkweekAsync(actor.CompanyId,
            new(input.Monday, input.Tuesday, input.Wednesday, input.Thursday, input.Friday, input.Saturday, input.Sunday),
            input.RowVersion, ct));
    }

    public Task<LeaveHolidayResponse> AddHolidayAsync(LeaveHolidayInput input, CancellationToken ct) => SaveAsync(null, input, ct);

    public Task<LeaveHolidayResponse> UpdateHolidayAsync(Guid id, LeaveHolidayInput input, CancellationToken ct) => SaveAsync(id, input, ct);

    public Task<bool> DeleteHolidayAsync(Guid id, byte[]? rowVersion, CancellationToken ct) =>
        configuration.DeleteHolidayAsync(access.RequireCompany(LeavePermissions.CalendarManage, write: true).CompanyId, id, rowVersion, ct);

    private async Task<LeaveHolidayResponse> SaveAsync(Guid? id, LeaveHolidayInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.CalendarManage, write: true);
        return ToResponse(await configuration.SaveHolidayAsync(actor.CompanyId, id,
            input.Date ?? throw new ArgumentException("A holiday date is required."), input.Name, input.RowVersion, ct));
    }

    private static LeaveWorkweekResponse ToResponse(WorkweekSnapshot week) => new(week.Days.Monday, week.Days.Tuesday, week.Days.Wednesday,
        week.Days.Thursday, week.Days.Friday, week.Days.Saturday, week.Days.Sunday, week.RowVersion);

    private static LeaveHolidayResponse ToResponse(HolidaySnapshot holiday) =>
        new(holiday.Id, holiday.Date, holiday.Name, holiday.CreatedAtUtc, holiday.UpdatedAtUtc, holiday.RowVersion);
}
