using System.Text.Json;
using Organization.Application.Interfaces;
using Timekeeping.Domain;

namespace Timekeeping.Application;

public sealed record AttendancePunch(string Id, string State, DateTimeOffset Time, string Source, string? Terminal);
public sealed record AttendanceWorkContext(ExpectedWorkDay Schedule, AttendancePunch[] Punches, string TimeZone)
{
    public AttendanceArrival? Arrival => AttendancePunchEstimates.Arrival(this);
    public AttendancePunch? Departure => AttendancePunchEstimates.Departure(this);
}

public interface IAttendanceRawEvidence
{
    Task<RawAttendanceTransaction[]> BetweenAsync(Guid company, Guid employee, DateTime startUtc, DateTime endUtc, CancellationToken ct);
}

public sealed class AttendanceWorkContextService(IExpectedWorkSource schedules, ITimekeepingOrganizationDirectory organization,
    ILeaveOrganizationDirectory employment, IAttendanceRawEvidence raw)
{
    public async Task<ExpectedWorkDay[]> SchedulesAsync(Guid company, Guid employee, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (from == default || to < from || to.DayNumber - from.DayNumber >= 31)
            throw new ArgumentException("Select a range of 1 to 31 work dates.");
        var rows = await schedules.ReadAsync(company, employee, from, to, ct);
        if (rows.Length != to.DayNumber - from.DayNumber + 1 || rows.Any(row => !row.IsPublished))
            throw new InvalidOperationException("Published schedules are required for all selected work dates.");
        foreach (var date in rows.Select(row => row.WorkDate))
            if (!(await employment.EmploymentsAsync(company, date, [employee], ct)).Any(row => row.IsEligible))
                throw new ArgumentException("This employment is ineligible on a selected work date.");
        return rows;
    }

    public async Task<AttendanceWorkContext> EvidenceAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct)
    {
        var schedule = (await SchedulesAsync(company, employee, date, date, ct))[0];
        var zoneId = schedule.TimeZoneId ?? await organization.TimeZoneAsync(company, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var from = schedule.FlexibleWindow?.EarliestTimeIn ?? schedule.StartsAt;
        var to = schedule.FlexibleWindow?.LatestTimeOut ?? schedule.EndsAt;
        var start = schedule.CaptureWindow?.CaptureStart ?? from ?? Local(date.ToDateTime(TimeOnly.MinValue), zone);
        var end = schedule.CaptureWindow?.CaptureEnd ?? to ?? Local(date.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
        if (from < start) start = from.Value;
        if (to > end) end = to.Value;
        // Include a bounded margin for early or late device events and keep the original timestamps.
        var found = await raw.BetweenAsync(company, employee, start.AddHours(-2).UtcDateTime, end.AddHours(2).UtcDateTime, ct);
        if (found.Length > 200) throw new InvalidOperationException("Too many punches are present for this work date. Review Raw Attendance Logs.");
        var punches = found.Select(row => new AttendancePunch(
            JsonSerializer.Serialize(new[] { row.SourceSystem, row.SourceInstance, row.SourceTransactionId }),
            row.PunchState, TimeZoneInfo.ConvertTime(new DateTimeOffset(row.PunchTimeUtc, TimeSpan.Zero), zone),
            row.SourceSystem, row.TerminalAlias)).ToArray();
        return new(schedule, punches, zoneId);
    }

    internal static DateTimeOffset Local(DateTime time, TimeZoneInfo zone)
    {
        if (time.Kind != DateTimeKind.Unspecified || time.Ticks % TimeSpan.TicksPerMinute != 0 ||
            zone.IsAmbiguousTime(time) || zone.IsInvalidTime(time))
            throw new ArgumentException("Use an unambiguous company-local time in whole minutes.");
        return new(time, zone.GetUtcOffset(time));
    }

    internal static DateTimeOffset ValidateTime(DateTime value, AttendanceWorkContext context)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(context.TimeZone);
        var resolved = Local(value, zone);
        var start = context.Schedule.FlexibleWindow?.EarliestTimeIn ?? context.Schedule.StartsAt;
        var end = context.Schedule.FlexibleWindow?.LatestTimeOut ?? context.Schedule.EndsAt;
        var first = context.Schedule.CaptureWindow?.CaptureStart ?? start;
        var last = context.Schedule.CaptureWindow?.CaptureEnd ?? end;
        if (start < first) first = start;
        if (end > last) last = end;
        if (resolved < first?.AddHours(-2) || resolved > last?.AddHours(2))
            throw new ArgumentException("Enter a time within the published work-date window.");
        return resolved;
    }

    internal static string? PunchRole(string state) => state.Trim().ToUpperInvariant() switch
    {
        "0" or "IN" or "CHECK IN" or "CHECK-IN" => "In",
        "1" or "OUT" or "CHECK OUT" or "CHECK-OUT" => "Out",
        "2" or "BREAK OUT" => "BreakStart",
        "3" or "BREAK IN" => "BreakEnd",
        _ => null
    };
}
