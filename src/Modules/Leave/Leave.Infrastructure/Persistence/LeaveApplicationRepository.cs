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
        var existing = await db.Applications.AsNoTracking()
            .Where(app => app.CompanyId == companyId && app.EmployeeId == employeeId &&
                (exceptId == null || app.Id != exceptId) &&
                (app.Status == LeaveApplicationStatus.SubmissionPending || app.Status == LeaveApplicationStatus.Pending ||
                    app.Status == LeaveApplicationStatus.Approved) &&
                app.StartDate <= calculation.EndDate && calculation.StartDate <= app.EndDate)
            .SelectMany(app => app.Days).Where(day => calculation.StartDate <= day.Date && day.Date <= calculation.EndDate)
            .Select(day => new { day.Date, day.Portion }).ToListAsync(ct);
        var dayPortions = calculation.Days.ToDictionary(day => day.Date, day => day.Portion);
        return existing.Any(day => dayPortions.TryGetValue(day.Date, out var portion) &&
            (portion == day.Portion || portion == LeaveDayPortion.Full || day.Portion == LeaveDayPortion.Full));
    }

    public Task<bool> PeriodHasApplicationsAsync(Guid companyId, Guid periodId, CancellationToken ct) =>
        db.Applications.AnyAsync(app => app.CompanyId == companyId && app.LeavePeriodId == periodId, ct);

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
