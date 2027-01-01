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

    private static readonly string[] InStates = ["0", "IN", "CHECK IN", "CHECK-IN", "TIME IN"];
    private static readonly string[] OutStates = ["1", "OUT", "CHECK OUT", "CHECK-OUT", "TIME OUT"];

    private IQueryable<RawAttendanceTransaction> Visible(Guid company, Guid[]? employees)
    {
        var query = db.RawAttendanceTransactions.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company);
        return employees is null ? query : query.Where(row => row.EmployeeId != null && employees.Contains(row.EmployeeId.Value));
    }

    public async Task<RawAttendanceDevice[]> DevicesAsync(Guid company, Guid[]? visibleEmployees, CancellationToken ct)
    {
        var devices = await Visible(company, visibleEmployees)
            .Where(row => row.TerminalSn != null || row.TerminalAlias != null)
            .Select(row => new { Id = (row.TerminalSn ?? row.TerminalAlias)!, row.TerminalAlias }).Distinct().ToArrayAsync(ct);
        return devices.GroupBy(device => device.Id)
            .Select(group => new RawAttendanceDevice(group.Key,
                group.Select(device => device.TerminalAlias).OfType<string>().Order().FirstOrDefault() ?? group.Key))
            .OrderBy(device => device.Name).ThenBy(device => device.Id).ToArray();
    }

    public async Task<RawAttendanceReadResult> ReadAsync(Guid company, Guid[]? visibleEmployees, RawAttendanceQuery filter, CancellationToken ct)
    {
        var query = Visible(company, visibleEmployees);
        if (filter.EmployeeId is Guid employee)
            query = query.Where(row => row.EmployeeId == employee);
        if (filter.FromDate is DateOnly from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue);
            query = query.Where(row => row.PunchTime >= start);
        }
        if (filter.ToDate is DateOnly to && to != DateOnly.MaxValue)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
            query = query.Where(row => row.PunchTime < end);
        }
        if (!string.IsNullOrWhiteSpace(filter.Device))
            query = query.Where(row => (row.TerminalSn ?? row.TerminalAlias) == filter.Device.Trim());
        if (filter.Mapping is { } mapping)
            query = query.Where(row => (row.EmployeeId != null) == (mapping == RawMapping.Matched));
        if (filter.DataSource is { } source)
            query = query.Where(row => (row.SourceSystem.ToUpper() == "SIMULATION") == (source == RawDataSource.Sample));
        if (filter.PunchKind is { } kind)
        {
            var states = kind == RawPunchKind.TimeIn ? InStates : OutStates;
            query = query.Where(row => states.Contains(row.PunchState.ToUpper()));
        }

        var counts = await query.GroupBy(_ => 1).Select(group => new
        {
            Total = group.Count(),
            TimeIn = group.Count(row => InStates.Contains(row.PunchState.ToUpper())),
            TimeOut = group.Count(row => OutStates.Contains(row.PunchState.ToUpper())),
            Unmatched = group.Count(row => row.EmployeeId == null)
        }).SingleOrDefaultAsync(ct);
        if (counts is null) return new([], 0, new(0, 0, 0));
        var sorted = filter.Sort switch
        {
            RawAttendanceSort.Oldest => query.OrderBy(row => row.PunchTime).ThenBy(row => row.PunchTimeUtc),
            RawAttendanceSort.BiometricsId => query.OrderBy(row => row.EmpCode).ThenByDescending(row => row.PunchTime),
            _ => query.OrderByDescending(row => row.PunchTime).ThenByDescending(row => row.PunchTimeUtc)
        };
        var items = await sorted.ThenBy(row => row.SourceSystem).ThenBy(row => row.SourceInstance)
            .ThenBy(row => row.SourceTransactionId).Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToArrayAsync(ct);
        return new(items, counts.Total, new(counts.TimeIn, counts.TimeOut, counts.Unmatched));
    }
}
