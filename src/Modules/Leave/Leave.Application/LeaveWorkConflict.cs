namespace Leave.Application;

public sealed record LeaveWorkConflictDay(DateOnly Date, Leave.Domain.LeaveCoveredInterval[]? CoveredIntervals);

/// <summary>Covered intervals for pending and approved leave, for already authorized work validation.</summary>
public interface ILeaveWorkConflictReader
{
    Task<LeaveWorkConflictDay[]> ReadAsync(Guid company, Guid employee, DateOnly from, DateOnly to, CancellationToken ct);
}
