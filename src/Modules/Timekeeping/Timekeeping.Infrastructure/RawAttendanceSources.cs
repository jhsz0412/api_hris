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

public sealed class SimulationAttendanceSeeder(RawAttendanceImportService import)
{
    public const string SourceSystemName = "Simulation";
    public const string SourceInstanceName = "local-simulation";
    public const string SourceZoneId = "Asia/Manila";
    public const string CheckInTransactionId = "SIM-20261228-0001";
    public const string CheckOutTransactionId = "SIM-20261228-0002";
    public static readonly DateOnly PunchDate = new(2026, 12, 28);

    public static RawAttendanceSourceBatch BuildBatch(string biometricsId)
    {
        if (string.IsNullOrWhiteSpace(biometricsId))
            throw new ArgumentException("A biometrics ID is required for simulation attendance.");
        var code = biometricsId.Trim();
        return new RawAttendanceSourceBatch(SourceSystemName, SourceInstanceName, SourceZoneId,
        [
            new RawAttendanceSourceRecord(1, code, new DateTime(2026, 12, 28, 7, 55, 0, DateTimeKind.Unspecified),
                "0", "1", "0", "SIM-TERMINAL-01", "Simulation Terminal", "Simulation Office",
                new DateTime(2026, 12, 28, 7, 55, 0, DateTimeKind.Unspecified), CheckInTransactionId),
            new RawAttendanceSourceRecord(2, code, new DateTime(2026, 12, 28, 17, 5, 0, DateTimeKind.Unspecified),
                "1", "1", "0", "SIM-TERMINAL-01", "Simulation Terminal", "Simulation Office",
                new DateTime(2026, 12, 28, 17, 5, 0, DateTimeKind.Unspecified), CheckOutTransactionId)
        ]);
    }

    public Task<RawAttendanceImportResult> SeedAsync(Guid companyId, string biometricsId,
        CancellationToken ct = default) =>
        import.ImportBatchAsync(companyId, BuildBatch(biometricsId), ct);
}
