using Leave.Application;
using Scheduling.Application;
using Timekeeping.Application;

namespace HrisSys.Api.Integrations;

internal sealed class AttendanceWorkConflicts(ILeaveWorkConflictReader leave, IScheduleOvertimeCheck overtime) : IAttendanceWorkConflicts
{
    public async Task<bool> LeaveAsync(Guid company, Guid employee, DateOnly date, ExpectedWorkInterval interval, CancellationToken ct)
    {
        var (from, to) = Adjacent(date);
        var rows = await leave.ReadAsync(company, employee, from, to, ct);
        return rows.Any(row => row.CoveredIntervals is { Length: > 0 } covered
            ? covered.Any(item => item.Start < interval.End && interval.Start < item.End)
            : row.Date == date || row.Date == DateOnly.FromDateTime(interval.End.AddTicks(-1).DateTime));
    }

    public async Task<bool> OvertimeAsync(Guid company, Guid employee, DateOnly date, ExpectedWorkInterval interval, CancellationToken ct)
    {
        var (from, to) = Adjacent(date);
        return (await overtime.OpenAsync(company, [employee], from, to, ct))
            .Any(row => row.StartsAt < interval.End && interval.Start < row.EndsAt);
    }

    private static (DateOnly From, DateOnly To) Adjacent(DateOnly date) =>
        (DateOnly.FromDayNumber(Math.Max(0, date.DayNumber - 1)),
            DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, date.DayNumber + 1)));
}
