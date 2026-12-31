using Payroll.Application;
using Scheduling.Application;

namespace HrisSys.Api.Integrations;

internal sealed class PayrollCompensationScheduleReader(IEmployeeScheduleCalendar calendar)
    : IPayrollCompensationScheduleReader
{
    public async Task<PayrollCompensationSchedule> ReadAsync(Guid companyId, Guid employeeId, DateOnly from,
        DateOnly to, CancellationToken ct)
    {
        var days = await calendar.ReadPublishedAsync(companyId, employeeId, from, to, ct);
        return new PayrollCompensationSchedule(companyId, employeeId, from, to, days.Select(day =>
        {
            var breaks = day.Breaks.Select(item => new PayrollWorkingBreak(item.Interval.Start, item.Interval.End,
                item.IsPaid, item.IsSegmentGap)).ToArray();
            var breakMinutes = (int)day.Breaks.Sum(item => (item.Interval.End - item.Interval.Start).TotalMinutes);
            var unpaidMinutes = (int)day.Breaks.Where(item => !item.IsPaid)
                .Sum(item => (item.Interval.End - item.Interval.Start).TotalMinutes);
            return new PayrollWorkingHoursDay(
                day.EmployeeId, day.WorkDate, day.Status.ToString(), day.HolidayName, day.ShiftCode, day.ShiftName,
                day.ShiftType?.ToString(), day.SchedulingMode?.ToString(), day.ShiftVersion, day.IsPublished,
                day.IsOvernight, day.TimeZoneId, day.StartsAt, day.EndsAt, day.ExpectedMinutes,
                breakMinutes, unpaidMinutes, breaks,
                (day.WorkingIntervals ?? []).Select(item => new PayrollWorkingInterval(item.Start, item.End)).ToArray(),
                day.FlexibleWindow is null ? null : new PayrollFlexibleWindow(
                    day.FlexibleWindow.EarliestTimeIn, day.FlexibleWindow.LatestTimeIn,
                    day.FlexibleWindow.LatestTimeOut, day.FlexibleWindow.CoreStart, day.FlexibleWindow.CoreEnd,
                    day.FlexibleWindow.RequiredNetMinutes, day.FlexibleWindow.BreakRule.ToString()),
                day.GracePeriodPreview is null ? null : new PayrollCaptureWindow(
                    day.GracePeriodPreview.CaptureStart, day.GracePeriodPreview.CaptureEnd,
                    day.GracePeriodPreview.Enabled, day.GracePeriodPreview.Minutes,
                    day.GracePeriodPreview.StartFromGrace, day.GracePeriodPreview.PreCaptureMinutes,
                    day.GracePeriodPreview.PostCaptureMinutes, day.GracePeriodPreview.GraceUntil),
                (day.ResolvedNightDifferentialWindows ?? []).Select(item => new PayrollNightDifferentialWindow(
                    item.Kind.ToString(), item.Interval.Start, item.Interval.End)).ToArray(),
                day.CalendarRevision);
        }).ToArray());
    }
}
