using Leave.Application;
using Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveApplicationRepository(LeaveDbContext db, LeaveWriteTransaction transaction) : ILeaveApplicationRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, LeaveWriteResources.Balances, change, ct);

    public Task<LeaveApplication?> FindAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<LeaveApplication> query = db.Applications.Include(app => app.Days);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(app => app.CompanyId == companyId && app.Id == id, ct);
    }

    public Task<LeaveApplication[]> ListAsync(Guid companyId, Guid? employeeId, Guid? authorUserId, int offset, CancellationToken ct) =>
        db.Applications.AsNoTracking().Where(app => app.CompanyId == companyId &&
            (employeeId != null && app.EmployeeId == employeeId || authorUserId != null && app.AuthorUserId == authorUserId))
            .OrderByDescending(app => app.CreatedAtUtc).ThenByDescending(app => app.Id).Skip(offset).Take(100).ToArrayAsync(ct);

    public async Task<bool> OverlapsAsync(Guid companyId, Guid employeeId, Guid? exceptId, LeaveCalculation calculation,
        CancellationToken ct)
    {
        var from = DateOnly.FromDayNumber(Math.Max(0, calculation.StartDate.DayNumber - 1));
        var to = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, calculation.EndDate.DayNumber + 1));
        var existing = await db.Applications.AsNoTracking()
            .Where(app => app.CompanyId == companyId && app.EmployeeId == employeeId &&
                (exceptId == null || app.Id != exceptId) &&
                (app.Status == LeaveApplicationStatus.SubmissionPending || app.Status == LeaveApplicationStatus.Pending ||
                    app.Status == LeaveApplicationStatus.Approved) &&
                app.StartDate <= to && from <= app.EndDate)
            .SelectMany(app => app.Days).Where(day => from <= day.Date && day.Date <= to).ToArrayAsync(ct);
        return existing.Select(day => day.Describe()).Any(day => calculation.Days.Any(requested =>
        {
            if (day.CoveredIntervals is { Length: > 0 } current && requested.CoveredIntervals is { Length: > 0 } proposed)
                return current.Any(left => proposed.Any(right => left.Start < right.End && right.Start < left.End));
            return day.Date == requested.Date && (day.Portion == requested.Portion ||
                day.Portion is LeaveDayPortion.Full or LeaveDayPortion.Hourly ||
                requested.Portion is LeaveDayPortion.Full or LeaveDayPortion.Hourly);
        }));
    }

    public Task<bool> PeriodHasApplicationsAsync(Guid companyId, Guid periodId, CancellationToken ct) =>
        db.Applications.AnyAsync(app => app.CompanyId == companyId && app.LeavePeriodId == periodId, ct);

    public async Task<LeaveApplicationCounts> CountsAsync(Guid companyId, Guid[]? employees, DateOnly today, CancellationToken ct)
    {
        var query = CompanyApplications(companyId, employees);
        var states = await query.GroupBy(app => app.Status).Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, ct);
        var upcoming = await query.CountAsync(app => app.Status == LeaveApplicationStatus.Approved &&
            app.Days.Any(day => day.Date >= today), ct);
        return new(states.GetValueOrDefault(LeaveApplicationStatus.SubmissionPending) + states.GetValueOrDefault(LeaveApplicationStatus.Pending),
            states.GetValueOrDefault(LeaveApplicationStatus.Approved), upcoming);
    }

    public Task<LeaveCalendarDate[]> ApprovedDaysAsync(Guid companyId, Guid[]? employees, DateOnly startDate, DateOnly endDate, CancellationToken ct) =>
        (from app in CompanyApplications(companyId, employees)
         where app.Status == LeaveApplicationStatus.Approved && app.StartDate <= endDate && startDate <= app.EndDate
         from day in app.Days
         where startDate <= day.Date && day.Date <= endDate
         select new LeaveCalendarDate(app.EmployeeId, day.Date,
             day.HourlyDays ?? (day.Portion == LeaveDayPortion.Full ? 1m : 0.5m))).ToArrayAsync(ct);

    private IQueryable<LeaveApplication> CompanyApplications(Guid companyId, Guid[]? employees)
    {
        var query = db.Applications.AsNoTracking().Where(app => app.CompanyId == companyId);
        return employees is null ? query : query.Where(app => employees.Contains(app.EmployeeId));
    }

    public void Add(LeaveApplication application) => db.Applications.Add(application);
    public void Remove(LeaveApplication application) => db.Applications.Remove(application);

    public Task<LeaveAttachment[]> AttachmentsAsync(Guid companyId, Guid applicationId, CancellationToken ct) =>
        db.Attachments.AsNoTracking().Where(file => file.CompanyId == companyId && file.ApplicationId == applicationId)
            .OrderBy(file => file.CreatedAtUtc).ThenBy(file => file.Id).ToArrayAsync(ct);

    public Task<LeaveAttachment?> AttachmentAsync(Guid companyId, Guid applicationId, Guid attachmentId, bool download, CancellationToken ct)
    {
        IQueryable<LeaveAttachment> query = db.Attachments;
        if (download) query = query.AsNoTracking().Include(file => file.Content);
        return query.SingleOrDefaultAsync(file => file.CompanyId == companyId && file.ApplicationId == applicationId && file.Id == attachmentId, ct);
    }

    public void AddAttachment(LeaveAttachment attachment) => db.Attachments.Add(attachment);
    public void RemoveAttachment(LeaveAttachment attachment) => db.Attachments.Remove(attachment);

    public Task<LeaveApplication[]> ListCompanyAsync(Guid companyId, LeaveAdminFilter filter, CancellationToken ct)
    {
        var query = db.Applications.AsNoTracking().Where(app => app.CompanyId == companyId);
        if (filter.EmployeeId is Guid employee) query = query.Where(app => app.EmployeeId == employee);
        if (filter.LeaveTypeId is Guid type) query = query.Where(app => app.LeaveTypeId == type);
        if (filter.Status is LeaveApplicationStatus status) query = query.Where(app => app.Status == status);
        if (filter.From is DateOnly from) query = query.Where(app => app.EndDate >= from);
        if (filter.To is DateOnly to) query = query.Where(app => app.StartDate <= to);
        return query.OrderByDescending(app => app.CreatedAtUtc).ThenByDescending(app => app.Id)
            .Skip(filter.Offset).Take(100).ToArrayAsync(ct);
    }

    public Task<LeaveApplicationEvent[]> HistoryAsync(Guid companyId, Guid applicationId, CancellationToken ct) =>
        db.ApplicationEvents.AsNoTracking().Where(entry => entry.CompanyId == companyId && entry.ApplicationId == applicationId)
            .OrderBy(entry => entry.Sequence).ToArrayAsync(ct);

    public void AddEvent(LeaveApplicationEvent entry) => db.ApplicationEvents.Add(entry);
}
