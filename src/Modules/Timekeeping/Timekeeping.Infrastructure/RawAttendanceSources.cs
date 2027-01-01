using Microsoft.EntityFrameworkCore;
using Timekeeping.Application;
using Timekeeping.Infrastructure.Persistence;

namespace Timekeeping.Infrastructure;

public sealed class LocalRawAttendanceSource(TimekeepingDbContext db) : IRawAttendanceSource
{
    public async Task<RawAttendanceSourceBatch[]> ReadAsync(Guid companyId, CancellationToken ct)
    {
        var rows = await db.RawAttendanceTransactions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.ImportedAtUtc).ThenBy(x => x.SourceSystem).ThenBy(x => x.SourceInstance)
            .ThenBy(x => x.SourceTransactionId).ToListAsync(ct);
        return rows.GroupBy(x => new { x.SourceSystem, x.SourceInstance, x.SourceTimeZoneId })
            .Select(group => new RawAttendanceSourceBatch(group.Key.SourceSystem, group.Key.SourceInstance,
                group.Key.SourceTimeZoneId,
                group.Select(x => new RawAttendanceSourceRecord(x.SourceRecordId, x.EmpCode, x.PunchTime,
                    x.PunchState, x.VerifyType, x.WorkCode, x.TerminalSn, x.TerminalAlias, x.AreaAlias,
                    x.UploadTime, x.SourceTransactionId)).ToArray()))
            .ToArray();
    }
}
