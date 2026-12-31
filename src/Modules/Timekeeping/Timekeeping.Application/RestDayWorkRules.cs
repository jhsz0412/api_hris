using Timekeeping.Domain;

namespace Timekeeping.Application;

public sealed record RestDayWorkInput(TimeOnly? FromTime, TimeOnly? ToTime, int EndDayOffset,
    int BreakMinutes, string Activities, bool RequiresOvertime);

public sealed record RestDayWorkSnapshot(ExpectedWorkDay Schedule, ExpectedWorkInterval Window, int BreakMinutes,
    int RequestedMinutes, string Activities, bool RequiresOvertime) : IAttendanceWindowSnapshot
{
    public ExpectedWorkInterval[] Windows => [Window];
}

public sealed class RestDayWorkRules(AttendanceWorkContextService context, IExpectedWorkSource schedules,
    IAttendanceWorkConflicts conflicts) : IAttendanceTypeRules
{
    public AttendanceApplicationType Type => AttendanceApplicationType.RestDayWork;

    public async Task<object> PreviewAsync(AttendanceApplication application, CancellationToken ct)
    {
        var input = AttendanceRuleInput.Read<RestDayWorkInput>(application);
        if (application.From != application.To || input.FromTime is not { } from || input.ToTime is not { } to)
            throw new ArgumentException("Select one rest date and enter the requested work times.");
        var activities = AttendanceWorkAuthorization.Text(input.Activities, "Expected activities", 1000);
        var day = (await context.SchedulesAsync(application.CompanyId, application.EmployeeId, application.From, application.To, ct))[0];
        if (day.Status != ExpectedWorkStatus.Rest)
            throw new InvalidOperationException("The selected work date is not a published rest day.");
        var span = AttendanceWorkAuthorization.LocalSpan(day, from, to, 0, input.EndDayOffset);
        var gross = AttendanceWorkAuthorization.Minutes([span]);
        if (input.BreakMinutes < 0 || input.BreakMinutes >= gross)
            throw new ArgumentException("Break minutes must be less than the requested work duration.");

        var first = DateOnly.FromDayNumber(Math.Max(DateOnly.MinValue.DayNumber, day.WorkDate.DayNumber - 1));
        var last = day.WorkDate.AddDays(input.EndDayOffset);
        var adjacent = await schedules.ReadAsync(application.CompanyId, application.EmployeeId, first, last, ct);
        if (adjacent.Any(other => other.WorkDate != day.WorkDate && other.IsPublished &&
            other.Status == ExpectedWorkStatus.Working && Overlaps(other, span)))
            throw new InvalidOperationException("The requested work overlaps a published shift on an adjacent work date.");
        await AttendanceWorkAuthorization.CheckConflictsAsync(conflicts, application, day.WorkDate, [span], ct);
        return new RestDayWorkSnapshot(day, span, input.BreakMinutes, gross - input.BreakMinutes, activities, input.RequiresOvertime);
    }

    private static bool Overlaps(ExpectedWorkDay day, ExpectedWorkInterval span) => day.FlexibleWindow is { } flexible
        ? flexible.EarliestTimeIn < span.End && span.Start < flexible.LatestTimeOut
        : day.WorkingIntervals.Any(item => item.Start < span.End && span.Start < item.End);
}
