using Leave.Application;
using Leave.Domain;
using Microsoft.EntityFrameworkCore;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveBalanceRepository(LeaveDbContext db, LeaveWriteTransaction transaction) : ILeaveBalanceRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);

    public Task<LeavePeriod[]> ListPeriodsAsync(Guid companyId, Guid? leaveTypeId, CancellationToken ct)
    {
        var query = db.LeavePeriods.AsNoTracking().Where(x => x.CompanyId == companyId);
        if (leaveTypeId is Guid typeId) query = query.Where(x => x.LeaveTypeId == typeId);
        return query.OrderBy(x => x.StartDate).ThenBy(x => x.Name).ToArrayAsync(ct);
    }

    public Task<LeavePeriod?> GetPeriodAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<LeavePeriod> query = db.LeavePeriods;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> PeriodOverlapsAsync(Guid companyId, Guid leaveTypeId, DateOnly startDate, DateOnly endDate,
        Guid? exceptId, CancellationToken ct) =>
        db.LeavePeriods.AnyAsync(x => x.CompanyId == companyId && x.LeaveTypeId == leaveTypeId &&
            x.StartDate <= endDate && startDate <= x.EndDate && (exceptId == null || x.Id != exceptId), ct);

    public Task<bool> PeriodHasAccountsAsync(Guid companyId, Guid leavePeriodId, CancellationToken ct) =>
        db.LeaveAccounts.AnyAsync(x => x.CompanyId == companyId && x.LeavePeriodId == leavePeriodId, ct);

    public void AddPeriod(LeavePeriod period) => db.LeavePeriods.Add(period);

    public void RemovePeriod(LeavePeriod period) => db.LeavePeriods.Remove(period);

    public Task<LeaveAccount?> GetAccountAsync(Guid companyId, Guid employeeId, Guid leaveTypeId, Guid leavePeriodId,
        bool track, CancellationToken ct)
    {
        IQueryable<LeaveAccount> query = db.LeaveAccounts;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.EmployeeId == employeeId &&
            x.LeaveTypeId == leaveTypeId && x.LeavePeriodId == leavePeriodId, ct);
    }

    public Task<LeaveAccount[]> ListAccountsAsync(Guid companyId, Guid? employeeId, Guid? leaveTypeId,
        Guid? leavePeriodId, CancellationToken ct)
    {
        var query = db.LeaveAccounts.AsNoTracking().Where(x => x.CompanyId == companyId);
        if (employeeId is Guid employee) query = query.Where(x => x.EmployeeId == employee);
        if (leaveTypeId is Guid typeId) query = query.Where(x => x.LeaveTypeId == typeId);
        if (leavePeriodId is Guid periodId) query = query.Where(x => x.LeavePeriodId == periodId);
        return query.OrderBy(x => x.EmployeeId).ThenBy(x => x.LeaveTypeId).ThenBy(x => x.LeavePeriodId).ToArrayAsync(ct);
    }

    public void AddAccount(LeaveAccount account) => db.LeaveAccounts.Add(account);

    public Task<LeaveLedgerEntry?> FindEntryByKeyAsync(Guid companyId, string idempotencyKey, CancellationToken ct) =>
        db.LeaveLedgerEntries.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CompanyId == companyId && x.IdempotencyKey == idempotencyKey, ct);

    public Task<bool> HasExpiredOvertimeCreditAsync(Guid company, Guid employee, Guid leaveType, Guid period, DateOnly date, CancellationToken ct) =>
        db.LeaveLedgerEntries.AnyAsync(credit => credit.CompanyId == company && credit.EmployeeId == employee && credit.LeaveTypeId == leaveType &&
            credit.LeavePeriodId == period && credit.EntryType == LeaveLedgerEntryType.OvertimeCredit && credit.ExpiresOn < date &&
            !db.LeaveLedgerEntries.Any(closed => closed.CompanyId == company && closed.OvertimeSourceId == credit.OvertimeSourceId &&
                closed.EntryType != LeaveLedgerEntryType.OvertimeCredit), ct);

    public Task<LeaveLedgerEntry[]> ListEntriesAsync(Guid companyId, Guid? employeeId, Guid? leaveTypeId,
        Guid? leavePeriodId, int take, CancellationToken ct)
    {
        var query = db.LeaveLedgerEntries.AsNoTracking().Where(x => x.CompanyId == companyId);
        if (employeeId is Guid employee) query = query.Where(x => x.EmployeeId == employee);
        if (leaveTypeId is Guid typeId) query = query.Where(x => x.LeaveTypeId == typeId);
        if (leavePeriodId is Guid periodId) query = query.Where(x => x.LeavePeriodId == periodId);
        return query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Take(take).ToArrayAsync(ct);
    }

    public void AddEntry(LeaveLedgerEntry entry) => db.LeaveLedgerEntries.Add(entry);

    public Task<LeaveLedgerEntry[]> BalanceEntriesAsync(Guid companyId, Guid[] employeeIds, Guid? leaveTypeId,
        Guid? leavePeriodId, CancellationToken ct) =>
        db.LeaveLedgerEntries.AsNoTracking().Where(entry => entry.CompanyId == companyId &&
            employeeIds.Contains(entry.EmployeeId) && (!leaveTypeId.HasValue || entry.LeaveTypeId == leaveTypeId) &&
            (!leavePeriodId.HasValue || entry.LeavePeriodId == leavePeriodId)).ToArrayAsync(ct);
}
