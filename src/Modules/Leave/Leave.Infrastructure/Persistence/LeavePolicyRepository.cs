using Leave.Application;
using Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeavePolicyRepository(LeaveDbContext db, LeaveWriteTransaction transaction) : ILeavePolicyRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);

    public Task<LeaveType[]> ListTypesAsync(Guid companyId, CancellationToken ct) =>
        db.LeaveTypes.AsNoTracking().Where(x => x.CompanyId == companyId)
            .Include(x => x.EmploymentTypeEligibilities)
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<LeaveType?> GetTypeAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<LeaveType> query = db.LeaveTypes.Include(x => x.EmploymentTypeEligibilities);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> CodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.LeaveTypes.AnyAsync(x => x.CompanyId == companyId && x.NormalizedCode == normalizedCode &&
            (exceptId == null || x.Id != exceptId), ct);

    public void AddType(LeaveType leaveType) => db.LeaveTypes.Add(leaveType);

    public void AddEligibility(LeaveTypeEligibility eligibility) => db.LeaveTypeEligibilities.Add(eligibility);

    public void RemoveEligibility(LeaveTypeEligibility eligibility) => db.LeaveTypeEligibilities.Remove(eligibility);

    public Task<CompanyWorkweek?> GetWorkweekAsync(Guid companyId, bool track, CancellationToken ct)
    {
        IQueryable<CompanyWorkweek> query = db.CompanyWorkweeks;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId, ct);
    }

    public void AddWorkweek(CompanyWorkweek workweek) => db.CompanyWorkweeks.Add(workweek);

    public Task<LeaveHoliday[]> HolidaysAsync(Guid companyId, CancellationToken ct) =>
        db.LeaveHolidays.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Date).ToArrayAsync(ct);

    public Task<LeaveHoliday?> GetHolidayAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<LeaveHoliday> query = db.LeaveHolidays;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> HolidayDateExistsAsync(Guid companyId, DateOnly date, Guid? exceptId, CancellationToken ct) =>
        db.LeaveHolidays.AnyAsync(x => x.CompanyId == companyId && x.Date == date &&
            (exceptId == null || x.Id != exceptId), ct);

    public void AddHoliday(LeaveHoliday holiday) => db.LeaveHolidays.Add(holiday);

    public void RemoveHoliday(LeaveHoliday holiday) => db.LeaveHolidays.Remove(holiday);
}
