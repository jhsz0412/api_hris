using Leave.Domain;

namespace Leave.Application;

public sealed class LeaveCalendarService(ILeaveAccess access, ILeavePolicyRepository repository,
    ILeaveCalendarProvider calendars)
{
    public async Task<LeaveCalendarResponse> GetAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.CalendarRead, write: false);
        var clock = await calendars.GetClockAsync(actor.CompanyId, ct);
        var workweek = await repository.GetWorkweekAsync(actor.CompanyId, track: false, ct);
        var holidays = await repository.HolidaysAsync(actor.CompanyId, ct);
        return new(workweek is null ? null : ToResponse(workweek), holidays.Select(ToResponse).ToArray(),
            clock.TimeZoneId, clock.LocalToday);
    }

    public async Task<LeaveWorkweekResponse> SaveWorkweekAsync(LeaveWorkweekInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var actor = access.RequireCompany(LeavePermissions.CalendarManage, write: true);
        var saved = await repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Calendar, async () =>
        {
            var existing = await repository.GetWorkweekAsync(actor.CompanyId, track: true, ct);
            if (existing is null)
            {
                if (input.RowVersion is { Length: > 0 })
                    throw new InvalidOperationException("Record changed. Reload and try again.");
                var created = CompanyWorkweek.Default(actor.CompanyId);
                created.Update(input.Monday, input.Tuesday, input.Wednesday, input.Thursday, input.Friday,
                    input.Saturday, input.Sunday);
                repository.AddWorkweek(created);
                return created;
            }

            LeavePolicyService.CheckVersion(existing.RowVersion, input.RowVersion);
            existing.Update(input.Monday, input.Tuesday, input.Wednesday, input.Thursday, input.Friday,
                input.Saturday, input.Sunday);
            return existing;
        }, ct);
        return ToResponse(saved);
    }

    public async Task<LeaveHolidayResponse> AddHolidayAsync(LeaveHolidayInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var actor = access.RequireCompany(LeavePermissions.CalendarManage, write: true);
        var saved = await repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Calendar, async () =>
        {
            var holiday = new LeaveHoliday
            {
                CompanyId = actor.CompanyId,
                Date = input.Date ?? throw new ArgumentException("A holiday date is required."),
                Name = input.Name
            };
            holiday.Validate();
            if (await repository.HolidayDateExistsAsync(actor.CompanyId, holiday.Date, null, ct))
                throw new InvalidOperationException("A holiday already exists on that date.");
            repository.AddHoliday(holiday);
            return holiday;
        }, ct);
        return ToResponse(saved);
    }

    public async Task<LeaveHolidayResponse> UpdateHolidayAsync(Guid id, LeaveHolidayInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var actor = access.RequireCompany(LeavePermissions.CalendarManage, write: true);
        var saved = await repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Calendar, async () =>
        {
            var holiday = await repository.GetHolidayAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Holiday not found.");
            LeavePolicyService.CheckVersion(holiday.RowVersion, input.RowVersion);
            holiday.Date = input.Date ?? throw new ArgumentException("A holiday date is required.");
            holiday.Name = input.Name;
            holiday.Validate();
            if (await repository.HolidayDateExistsAsync(actor.CompanyId, holiday.Date, id, ct))
                throw new InvalidOperationException("A holiday already exists on that date.");
            return holiday;
        }, ct);
        return ToResponse(saved);
    }

    public Task<bool> DeleteHolidayAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.CalendarManage, write: true);
        return repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Calendar, async () =>
        {
            var holiday = await repository.GetHolidayAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Holiday not found.");
            LeavePolicyService.CheckVersion(holiday.RowVersion, rowVersion);
            repository.RemoveHoliday(holiday);
            return true;
        }, ct);
    }

    private static LeaveWorkweekResponse ToResponse(CompanyWorkweek workweek) =>
        new(workweek.Monday, workweek.Tuesday, workweek.Wednesday, workweek.Thursday, workweek.Friday,
            workweek.Saturday, workweek.Sunday, workweek.RowVersion);

    private static LeaveHolidayResponse ToResponse(LeaveHoliday holiday) =>
        new(holiday.Id, holiday.Date, holiday.Name, holiday.CreatedAtUtc, holiday.UpdatedAtUtc, holiday.RowVersion);
}
