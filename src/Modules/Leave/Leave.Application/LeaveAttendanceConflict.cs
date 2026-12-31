namespace Leave.Application;

public interface ILeaveAttendanceConflict
{
    Task<bool> OverlapsAsync(Guid company, Guid employee, DateOnly workDate, DateTimeOffset? start,
        DateTimeOffset? end, CancellationToken ct);
}
