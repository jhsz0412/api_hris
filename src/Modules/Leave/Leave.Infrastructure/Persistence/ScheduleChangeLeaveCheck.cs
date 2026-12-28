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

    public Task<LeaveScheduleConflictDay[]> DaysAsync(Guid company, Guid[] employees, DateOnly start, DateOnly to, CancellationToken ct) =>
        (from app in db.Applications
         where app.CompanyId == company && employees.Contains(app.EmployeeId) &&
               (app.Status == LeaveApplicationStatus.SubmissionPending || app.Status == LeaveApplicationStatus.Pending ||
                app.Status == LeaveApplicationStatus.Approved) && app.StartDate <= to && start <= app.EndDate
         from day in app.Days
         where day.Date >= start && day.Date <= to
         select new LeaveScheduleConflictDay(app.EmployeeId, day.Date)).Distinct().ToArrayAsync(ct);
}
