using Scheduling.Application;
using Timekeeping.Application;

namespace HrisSys.Api.Integrations;

internal sealed class SchedulingExpectedWorkSource(IEmployeeScheduleCalendar calendar) : IExpectedWorkSource
{
    public async Task<ExpectedWorkDay[]> ReadAsync(Guid companyId, Guid employeeId, DateOnly from, DateOnly to,
        CancellationToken ct)
    {
        var days = await calendar.ReadPublishedAsync(companyId, employeeId, from, to, ct);
        return days.Select(day => new ExpectedWorkDay(
            day.EmployeeId, day.WorkDate, (ExpectedWorkStatus)(int)day.Status, day.IsPublished, day.RevisionId,
            day.ShiftCode, day.ShiftName, day.ShiftType?.ToString(), day.SchedulingMode?.ToString(), day.ShiftVersion,
            day.IsOvernight, day.TimeZoneId, day.StartsAt, day.EndsAt, day.ExpectedMinutes,
            day.Breaks.Select(item => new ExpectedWorkBreak(item.Interval.Start, item.Interval.End, item.IsPaid,
                item.IsSegmentGap)).ToArray(),
            (day.WorkingIntervals ?? []).Select(item => new ExpectedWorkInterval(item.Start, item.End)).ToArray(),
            day.FlexibleWindow is null ? null : new ExpectedWorkFlexibleWindow(
                day.FlexibleWindow.EarliestTimeIn, day.FlexibleWindow.LatestTimeIn, day.FlexibleWindow.LatestTimeOut,
                day.FlexibleWindow.CoreStart, day.FlexibleWindow.CoreEnd, day.FlexibleWindow.RequiredNetMinutes,
                day.FlexibleWindow.BreakRule.ToString()),
            day.GracePeriodPreview is null ? null : new ExpectedWorkCaptureWindow(
                day.GracePeriodPreview.CaptureStart, day.GracePeriodPreview.CaptureEnd,
                day.GracePeriodPreview.Enabled, day.GracePeriodPreview.Minutes,
                day.GracePeriodPreview.StartFromGrace, day.GracePeriodPreview.PreCaptureMinutes,
                day.GracePeriodPreview.PostCaptureMinutes, day.GracePeriodPreview.GraceUntil),
            (day.ResolvedNightDifferentialWindows ?? []).Select(item => new ExpectedWorkNightDifferential(
                item.Kind.ToString(), item.Interval.Start, item.Interval.End)).ToArray(),
            day.HolidayName, day.CalendarRevision)).ToArray();
    }
}
