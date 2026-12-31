using Timekeeping.Domain;

namespace Timekeeping.Application;

public interface IAttendanceWorkConflicts
{
    Task<bool> LeaveAsync(Guid company, Guid employee, DateOnly date, ExpectedWorkInterval interval, CancellationToken ct);
    Task<bool> OvertimeAsync(Guid company, Guid employee, DateOnly date, ExpectedWorkInterval interval, CancellationToken ct);
}

public sealed record TardinessInput(int ExcusedMinutes, string Category);
public sealed record UndertimeInput(DateTime RequestedTimeOut);
public sealed record AttendanceTimeSnapshot(ExpectedWorkDay Schedule, AttendancePunch? Evidence,
    DateTimeOffset ScheduledTime, DateTimeOffset RequestedTime, int RequestedMinutes, int? EstimatedMinutes,
    string? Category, ExpectedWorkInterval Window) : IAttendanceWindowSnapshot
{
    public ExpectedWorkInterval[] Windows => [Window];
}
public sealed record AttendanceArrival(DateTimeOffset Scheduled, AttendancePunch Punch, int Minutes);

public static class AttendancePunchEstimates
{
    public static AttendanceArrival? Arrival(AttendanceWorkContext work)
    {
        var expected = work.Schedule.FlexibleWindow?.LatestTimeIn ?? work.Schedule.StartsAt;
        var actual = work.Punches.Where(punch => AttendanceWorkContextService.PunchRole(punch.State) == "In")
            .OrderBy(punch => punch.Time).FirstOrDefault();
        if (expected is not DateTimeOffset scheduled || actual is null) return null;
        var capture = work.Schedule.CaptureWindow;
        var threshold = scheduled.AddMinutes(capture is { GraceEnabled: true } ? capture.GraceMinutes : 0);
        var baseline = capture is { GraceEnabled: true, StartFromGrace: true } ? threshold : scheduled;
        var minutes = actual.Time <= threshold ? 0 : (int)(actual.Time - baseline).TotalMinutes;
        return new(scheduled, actual, minutes);
    }

    public static AttendancePunch? Departure(AttendanceWorkContext work) => work.Punches
        .Where(punch => AttendanceWorkContextService.PunchRole(punch.State) == "Out").MaxBy(punch => punch.Time);
}

public sealed class ExcuseTardinessRules(AttendanceWorkContextService contexts, IAttendanceWorkConflicts conflicts, TimeProvider clock)
    : IAttendanceTypeRules
{
    public AttendanceApplicationType Type => AttendanceApplicationType.ExcuseTardiness;

    public async Task<object> PreviewAsync(AttendanceApplication application, CancellationToken ct)
    {
        if (application.From != application.To) throw new ArgumentException("Select one work date for tardiness.");
        var work = await contexts.EvidenceAsync(application.CompanyId, application.EmployeeId, application.From, ct);
        if (work.Schedule.Status != ExpectedWorkStatus.Working || AttendancePunchEstimates.Arrival(work) is not { Minutes: > 0 } arrival ||
            arrival.Punch.Time > clock.GetUtcNow())
            throw new ArgumentException("An identifiable late time-in punch on a published working shift is required.");
        var input = AttendanceRuleInput.Read<TardinessInput>(application);
        var category = input.Category?.Trim() ?? "";
        if (input.ExcusedMinutes < 1 || input.ExcusedMinutes > arrival.Minutes || category.Length is < 1 or > 80)
            throw new ArgumentException("Enter a reason category and requested minutes within the attendance estimate.");
        var window = new ExpectedWorkInterval(arrival.Punch.Time.AddMinutes(-input.ExcusedMinutes), arrival.Punch.Time);
        if (await conflicts.LeaveAsync(application.CompanyId, application.EmployeeId, application.From, window, ct))
            throw new InvalidOperationException("The requested exception overlaps pending or approved leave.");
        return new AttendanceTimeSnapshot(work.Schedule, arrival.Punch, arrival.Scheduled, arrival.Punch.Time,
            input.ExcusedMinutes, arrival.Minutes, category, window);
    }
}

public sealed class UndertimeApplicationRules(AttendanceWorkContextService contexts, IAttendanceWorkConflicts conflicts)
    : IAttendanceTypeRules
{
    public AttendanceApplicationType Type => AttendanceApplicationType.Undertime;

    public async Task<object> PreviewAsync(AttendanceApplication application, CancellationToken ct)
    {
        if (application.From != application.To) throw new ArgumentException("Select one work date for undertime.");
        var work = await contexts.EvidenceAsync(application.CompanyId, application.EmployeeId, application.From, ct);
        if (work.Schedule.Status != ExpectedWorkStatus.Working || work.Schedule.EndsAt is not DateTimeOffset end)
            throw new ArgumentException("Undertime requires a published working shift with a scheduled end.");
        var input = AttendanceRuleInput.Read<UndertimeInput>(application);
        var departure = AttendanceWorkContextService.ValidateTime(input.RequestedTimeOut, work);
        if (departure <= work.Schedule.StartsAt || departure >= end)
            throw new ArgumentException("Requested time out must be inside the published shift.");
        var minutes = work.Schedule.WorkingIntervals.Sum(interval =>
            Math.Max(0, (int)(interval.End - (interval.Start > departure ? interval.Start : departure)).TotalMinutes));
        if (minutes <= 0) throw new ArgumentException("The request must cover remaining scheduled working minutes.");
        var window = new ExpectedWorkInterval(departure, end);
        if (await conflicts.LeaveAsync(application.CompanyId, application.EmployeeId, application.From, window, ct))
            throw new InvalidOperationException("The requested exception overlaps pending or approved leave.");
        return new AttendanceTimeSnapshot(work.Schedule, AttendancePunchEstimates.Departure(work), end, departure,
            minutes, null, null, window);
    }
}
