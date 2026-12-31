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
        var revisionIds = days.Values.Where(day => day.ShiftRevisionId is not null)
            .Select(day => day.ShiftRevisionId!.Value).Distinct().ToArray();
        var shiftRevisions = new Dictionary<Guid, ShiftDefinition>();
        if (revisionIds.Length > 0)
        {
            foreach (var shift in await store.ShiftRevisionsAsync(companyId, revisionIds, ct))
                shiftRevisions[shift.Id] = shift;
        }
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
                ShiftDefinition? publishedShift = null;
                if (published.ShiftRevisionId is Guid shiftRevision)
                    shiftRevisions.TryGetValue(shiftRevision, out publishedShift);
                var view = Describe(published, true, publishedShift);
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

    internal static ScheduleDayView Describe(EmployeeScheduleDay day, bool published, ShiftDefinition? shift = null)
    {
        var breaks = JsonSerializer.Deserialize<ResolvedBreak[]>(day.BreaksJson) ?? [];
        var view = new ScheduleDayView(day.EmployeeId, day.WorkDate, day.Status, published,
            published ? day.Id : null, published ? day.Revision : null, day.PatternVersionId, day.ShiftRevisionId,
            day.ShiftName, day.TimeZoneId, day.StartsAt, day.EndsAt, day.ExpectedMinutes, breaks,
            WorkingIntervals(day.StartsAt, day.EndsAt, breaks), published ? day.Id.ToString("D") : null);
        if (shift is null) return view;

        TimeZoneInfo? zone = null;
        if (!string.IsNullOrWhiteSpace(day.TimeZoneId))
        {
            try { zone = TimeZoneInfo.FindSystemTimeZoneById(day.TimeZoneId); }
            catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        }
        ResolvedShift? resolved = null;
        if (day.StartsAt.HasValue && zone is not null)
        {
            try { resolved = shift.Resolve(day.WorkDate, zone); }
            catch (ArgumentException) { }
        }
        GracePeriodPreview? grace = null;
        if (day.StartsAt is DateTimeOffset starts && day.EndsAt is DateTimeOffset ends)
        {
            grace = new(shift.GracePeriodEnabled, shift.GracePeriodMinutes, shift.StartFromGrace,
                shift.PreCaptureMinutes, shift.PostCaptureMinutes,
                starts.AddMinutes(-shift.PreCaptureMinutes), ends.AddMinutes(shift.PostCaptureMinutes),
                shift.GracePeriodEnabled && shift.StartFromGrace ? starts.AddMinutes(shift.GracePeriodMinutes) : null);
        }
        return view with
        {
            ShiftOvertime = OvertimeSnapshot(shift),
            NightDifferential = NightDifferentialSnapshot(shift),
            ShiftCode = shift.Code,
            ShiftType = shift.ShiftType,
            SchedulingMode = shift.SchedulingMode,
            ShiftVersion = shift.Version,
            IsOvernight = IsOvernight(day, zone, shift) ||
                resolved?.Flexible?.LatestTimeOut.Date > day.WorkDate.ToDateTime(TimeOnly.MinValue),
            FlexibleWindow = resolved?.Flexible,
            GracePeriodPreview = grace,
            ResolvedNightDifferentialWindows = resolved?.NightDifferentialWindows?.ToArray() ?? []
        };
    }

    private static bool IsOvernight(EmployeeScheduleDay day, TimeZoneInfo? zone, ShiftDefinition shift)
    {
        if (day.StartsAt is DateTimeOffset start && day.EndsAt is DateTimeOffset end)
        {
            if (zone is not null)
                return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(end, zone).DateTime) >
                    DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(start, zone).DateTime);
            return end.Date > start.Date;
        }
        return shift.EndDayOffset > 0 || shift.Segments.Any(segment => segment.EndMinute > 1440);
    }

    internal static ScheduleDayView ApplyHoliday(ScheduleDayView view, SchedulingHoliday? holiday, bool workAuthorized) =>
        holiday is null ? view : workAuthorized
            ? view with { HolidayName = holiday.Name, CalendarRevision = HolidayRevision(view, holiday) }
            : OverrideHoliday(view, holiday);

    private static ScheduleDayView OverrideHoliday(ScheduleDayView view, SchedulingHoliday holiday) => view with
    {
        Status = ScheduleDayStatus.Holiday, StartsAt = null, EndsAt = null, ExpectedMinutes = 0,
        WorkingIntervals = [], Breaks = [], HolidayName = holiday.Name,
        IsOvernight = false, FlexibleWindow = null, GracePeriodPreview = null,
        ResolvedNightDifferentialWindows = [], CalendarRevision = HolidayRevision(view, holiday)
    };

    private static string HolidayRevision(ScheduleDayView view, SchedulingHoliday holiday) =>
        view.CalendarRevision + "/holiday:" + holiday.Id.ToString("D") + "/" + Convert.ToBase64String(holiday.RowVersion);

    internal static ShiftInterval[] WorkingIntervals(DateTimeOffset? start, DateTimeOffset? end, ResolvedBreak[] breaks)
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

    private static ShiftOvertimeInput OvertimeSnapshot(ShiftDefinition shift) =>
        new(shift.OvertimeMaximumApplicationMinutes, shift.OvertimeMaximumUnpaidBreakMinutes,
            shift.OvertimeMaximumDailyMinutes, shift.OvertimeMinimumDailyMinutes, shift.OvertimeMinimumApplicationMinutes,
            shift.OvertimeAllowBeforeShift, shift.OvertimeAllowAfterShift, shift.OvertimeAutoBreakThresholdMinutes,
            shift.OvertimeAutoBreakDeductionMinutes);

    private static ShiftNightDifferentialInput[] NightDifferentialSnapshot(ShiftDefinition shift) =>
        shift.NightDifferentialWindows.Where(item => item.Enabled).OrderBy(item => item.Kind)
            .Select(item => new ShiftNightDifferentialInput(item.Kind, item.Enabled, item.StartDayOffset,
                item.StartTime, item.EndDayOffset, item.EndTime)).ToArray();
}

internal static class ScheduleDates
{
    internal static IEnumerable<DateOnly> Range(DateOnly from, DateOnly to) =>
        Enumerable.Range(from.DayNumber, to.DayNumber - from.DayNumber + 1).Select(DateOnly.FromDayNumber);
}
