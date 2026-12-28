using System.Text.Json;
using Organization.Application.Interfaces;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed class EmployeeScheduleCalendar(ISchedulingStore store, ICompanyContext companies,
    ILeaveOrganizationDirectory organization) : IEmployeeScheduleCalendar
{
    public Task<ScheduleDayView[]> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct) =>
        ReadAsync(companyId, employeeId, from, to, allowLegacy: true, ct);

    public Task<ScheduleDayView[]> ReadPublishedAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct) =>
        ReadAsync(companyId, employeeId, from, to, allowLegacy: false, ct);

    private async Task<ScheduleDayView[]> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to, bool allowLegacy,
        CancellationToken ct)
    {
        if (companies.CompanyId != companyId || !companies.CanReadCompany(companyId))
            throw new UnauthorizedAccessException();
        PatternService.ValidateRange(from, to, allowLegacy ? 366 : 93);
        if ((await organization.EmploymentsAsync(companyId, from, [employeeId], ct)).Length == 0)
            throw new KeyNotFoundException("Employment not found in this company.");
        var days = (await store.PublishedAsync(companyId, [employeeId], from, to, ct)).ToDictionary(day => day.WorkDate);
        var holidays = (await store.HolidaysAsync(companyId, from, to, ct)).ToDictionary(holiday => holiday.Date);
        var effective = allowLegacy ? await store.FirstScheduledDateAsync(companyId, employeeId, ct) : from;
        var workweek = allowLegacy && (effective == null || from < effective) ? await store.WorkweekAsync(companyId, false, ct) : null;
        var zone = workweek is not null ? await organization.TimeZoneAsync(companyId, ct) : null;
        return ScheduleDates.Range(from, to).Select(Resolve).ToArray();

        ScheduleDayView Resolve(DateOnly date)
        {
            var holiday = holidays.GetValueOrDefault(date);
            if (days.TryGetValue(date, out var published))
            {
                var view = Describe(published, true);
                if (holiday is null) return view;
                return published.HolidayWorkAuthorized ? view with { HolidayName = holiday.Name, CalendarRevision = HolidayRevision(view, holiday) }
                    : OverrideHoliday(view, holiday);
            }
            if (workweek is null || effective != null && date >= effective) return Missing(employeeId, date);
            var legacy = Missing(employeeId, date) with
            {
                Status = workweek.Days.WorksOn(date.DayOfWeek) ? ScheduleDayStatus.Working : ScheduleDayStatus.Rest,
                IsLegacy = true, TimeZoneId = zone, CalendarRevision = "week:" + Convert.ToBase64String(workweek.RowVersion)
            };
            return holiday is null ? legacy : OverrideHoliday(legacy, holiday);
        }
    }

    internal static ScheduleDayView Describe(EmployeeScheduleDay day, bool published)
    {
        var breaks = JsonSerializer.Deserialize<ResolvedBreak[]>(day.BreaksJson) ?? [];
        return new(day.EmployeeId, day.WorkDate, day.Status, published, published ? day.Id : null, published ? day.Revision : null,
            day.PatternVersionId, day.ShiftRevisionId, day.ShiftName, day.TimeZoneId, day.StartsAt, day.EndsAt, day.ExpectedMinutes,
            breaks, WorkingIntervals(day.StartsAt, day.EndsAt, breaks), published ? day.Id.ToString("D") : null);
    }

    private static ScheduleDayView OverrideHoliday(ScheduleDayView view, SchedulingHoliday holiday) => view with
    {
        Status = ScheduleDayStatus.Holiday, StartsAt = null, EndsAt = null, ExpectedMinutes = 0,
        WorkingIntervals = [], Breaks = [], HolidayName = holiday.Name,
        CalendarRevision = HolidayRevision(view, holiday)
    };

    private static string HolidayRevision(ScheduleDayView view, SchedulingHoliday holiday) =>
        view.CalendarRevision + "/holiday:" + holiday.Id.ToString("D") + "/" + Convert.ToBase64String(holiday.RowVersion);

    private static ShiftInterval[] WorkingIntervals(DateTimeOffset? start, DateTimeOffset? end, ResolvedBreak[] breaks)
    {
        if (start is not DateTimeOffset cursor || end is not DateTimeOffset finish) return [];
        var intervals = new List<ShiftInterval>();
        foreach (var unpaid in breaks.Where(item => !item.IsPaid).OrderBy(item => item.Interval.Start))
        {
            if (cursor < unpaid.Interval.Start) intervals.Add(new(cursor, unpaid.Interval.Start));
            cursor = unpaid.Interval.End;
        }
        if (cursor < finish) intervals.Add(new(cursor, finish));
        return intervals.ToArray();
    }

    internal static ScheduleDayView Missing(Guid employee, DateOnly date) => new(employee, date, ScheduleDayStatus.Missing,
        false, null, null, null, null, null, null, null, null, 0, []);
}

internal static class ScheduleDates
{
    internal static IEnumerable<DateOnly> Range(DateOnly from, DateOnly to) =>
        Enumerable.Range(from.DayNumber, to.DayNumber - from.DayNumber + 1).Select(DateOnly.FromDayNumber);
}
