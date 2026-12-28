using Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Scheduling.Application;

namespace Leave.Infrastructure.Persistence;

internal sealed class ScheduleChangeLeaveCheck(LeaveDbContext db) : IScheduleChangeLeaveCheck
{
    public Task<bool> HasLeaveAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct) =>
        db.Applications.AnyAsync(app => app.CompanyId == company && app.EmployeeId == employee &&
            (app.Status == LeaveApplicationStatus.SubmissionPending || app.Status == LeaveApplicationStatus.Pending ||
             app.Status == LeaveApplicationStatus.Approved) && app.Days.Any(day => day.Date == date), ct);
}
