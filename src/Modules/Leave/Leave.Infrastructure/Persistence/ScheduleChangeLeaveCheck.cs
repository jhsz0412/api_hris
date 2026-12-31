using Leave.Domain;
using Leave.Application;
using Microsoft.EntityFrameworkCore;
using Scheduling.Application;

namespace Leave.Infrastructure.Persistence;

internal sealed class ScheduleChangeLeaveCheck(LeaveDbContext db) : IScheduleChangeLeaveCheck, ILeaveWorkConflictReader
{
    public Task<bool> HasLeaveAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct) =>
        db.Applications.AnyAsync(app => app.CompanyId == company && app.EmployeeId == employee &&
            (app.Status == LeaveApplicationStatus.SubmissionPending || app.Status == LeaveApplicationStatus.Pending ||
             app.Status == LeaveApplicationStatus.Approved) && app.Days.Any(day => day.Date == date), ct);

    public async Task<LeaveScheduleConflictDay[]> DaysAsync(Guid company, Guid[] employees, DateOnly start, DateOnly to, CancellationToken ct)
    {
        var rows = await (from app in db.Applications
                          where app.CompanyId == company && employees.Contains(app.EmployeeId) &&
                                (app.Status == LeaveApplicationStatus.SubmissionPending || app.Status == LeaveApplicationStatus.Pending ||
                                 app.Status == LeaveApplicationStatus.Approved) && app.StartDate <= to && start <= app.EndDate
                          from day in app.Days
                          where day.Date >= start && day.Date <= to
                          select new
                          {
                              app.EmployeeId, Date = day.Date, ApplicationId = app.Id, app.Status,
                              app.StartDate, app.EndDate
                          }).AsNoTracking().ToArrayAsync(ct);
        return rows.Select(row => new LeaveScheduleConflictDay(row.EmployeeId, row.Date, row.ApplicationId,
            row.Status.ToString(), row.StartDate, row.EndDate)).Distinct().ToArray();
    }

    public async Task<LeaveWorkConflictDay[]> ReadAsync(Guid company, Guid employee, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var days = await db.Applications.AsNoTracking()
            .Where(app => app.CompanyId == company && app.EmployeeId == employee && app.StartDate <= to && from <= app.EndDate &&
                (app.Status == LeaveApplicationStatus.SubmissionPending || app.Status == LeaveApplicationStatus.Pending ||
                 app.Status == LeaveApplicationStatus.Approved))
            .SelectMany(app => app.Days).Where(day => from <= day.Date && day.Date <= to).ToArrayAsync(ct);
        return days.Select(day => new LeaveWorkConflictDay(day.Date, day.Describe().CoveredIntervals?.ToArray())).ToArray();
    }
}
