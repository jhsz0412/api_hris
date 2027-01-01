using Microsoft.EntityFrameworkCore;
using Timekeeping.Application;
using Timekeeping.Domain;
using Timekeeping.Infrastructure.Persistence;

namespace Timekeeping.Infrastructure.Repositories;

public sealed class RawAttendanceRepository(TimekeepingDbContext db) : IRawAttendanceRepository, IAttendanceRawEvidence
{
    public Task<RawAttendanceTransaction[]> BetweenAsync(Guid company, Guid employee, DateTime startUtc, DateTime endUtc, CancellationToken ct) =>
        db.RawAttendanceTransactions.AsNoTracking().Where(row => row.CompanyId == company && row.EmployeeId == employee &&
            row.PunchTimeUtc >= startUtc && row.PunchTimeUtc <= endUtc).OrderBy(row => row.PunchTimeUtc)
            .ThenBy(row => row.SourceSystem).ThenBy(row => row.SourceInstance).ThenBy(row => row.SourceTransactionId).Take(201).ToArrayAsync(ct);

    public async Task<HashSet<string>> ExistingTransactionIdsAsync(Guid companyId, string sourceSystem, string sourceInstance,
        string[] transactionIds, CancellationToken ct)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var batch in transactionIds.Chunk(1000))
            existing.UnionWith(await db.RawAttendanceTransactions.IgnoreQueryFilters().AsNoTracking()
                .Where(row => row.CompanyId == companyId && row.SourceSystem == sourceSystem &&
                    row.SourceInstance == sourceInstance && batch.Contains(row.SourceTransactionId))
                .Select(row => row.SourceTransactionId).ToArrayAsync(ct));
        return existing;
    }

    public void Add(RawAttendanceTransaction transaction) => db.RawAttendanceTransactions.Add(transaction);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    public async Task<RawAttendanceReadResult> ReadAsync(RawAttendanceReadRequest request, CancellationToken ct)
    {
        var query = db.RawAttendanceTransactions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.CompanyId == request.CompanyId);
        if (request.AllowedEmployeeIds is Guid[] allowed)
            query = query.Where(x => x.EmployeeId != null && allowed.Contains(x.EmployeeId.Value));
        if (request.EmployeeId is Guid employeeId)
            query = query.Where(x => x.EmployeeId == employeeId);
        if (request.FromDate is DateOnly from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue);
            query = query.Where(x => x.PunchTime >= start);
        }
        if (request.ToDate is DateOnly to)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
            query = query.Where(x => x.PunchTime < end);
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(x => x.PunchTime).ThenByDescending(x => x.PunchTimeUtc)
            .ThenBy(x => x.SourceSystem).ThenBy(x => x.SourceInstance).ThenBy(x => x.SourceTransactionId)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(ct);
        return new RawAttendanceReadResult(rows.Select(row => new RawAttendanceStoredRow(row, null, null)).ToArray(),
            total);
    }
}
