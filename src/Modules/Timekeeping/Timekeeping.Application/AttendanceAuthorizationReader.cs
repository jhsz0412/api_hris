using Timekeeping.Domain;

namespace Timekeeping.Application;

/// <summary>Read-only reconciliation input for trusted Timekeeping consumers operating in one company.</summary>
public interface IAttendanceAuthorizationReader
{
    Task<AttendanceAuthorization[]> ApprovedAsync(Guid company, Guid employee, DateOnly from, DateOnly to, CancellationToken ct);
}
