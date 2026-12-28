using Organization.Application.Interfaces;
using Timekeeping.Domain;

namespace Timekeeping.Application;

public sealed class RawAttendanceImportService(
    IRawAttendanceSource source,
    ITimekeepingOrganizationDirectory organization,
    IRawAttendanceRepository repository,
    TimeProvider clock)
{
    public async Task<RawAttendanceImportResult> ImportAsync(Guid companyId, CancellationToken ct)
    {
        var batches = await source.ReadAsync(companyId, ct);
        return await ImportAsync(companyId, batches, ct);
    }

    public async Task<RawAttendanceImportResult> ImportAsync(Guid companyId,
        IReadOnlyCollection<RawAttendanceSourceBatch> batches, CancellationToken ct)
    {
        var imported = 0;
        var skipped = 0;
        var matched = 0;
        var unmatched = 0;
        foreach (var batch in batches)
        {
            var result = await ImportBatchAsync(companyId, batch, ct);
            imported += result.Imported;
            skipped += result.Skipped;
            matched += result.Matched;
            unmatched += result.Unmatched;
        }
        return new RawAttendanceImportResult(imported, skipped, matched, unmatched);
    }

    public async Task<RawAttendanceImportResult> ImportBatchAsync(Guid companyId,
        RawAttendanceSourceBatch batch, CancellationToken ct)
    {
        if (companyId == Guid.Empty) throw new ArgumentException("Company is required for attendance import.");
        var sourceSystem = ValidateSourceField(batch.SourceSystem, 50, "Source system");
        var sourceInstance = ValidateSourceField(batch.SourceInstance, 100, "Source instance");
        var timeZoneId = ValidateSourceField(batch.SourceTimeZoneId, 100, "Source time zone");
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { throw new ArgumentException("Unknown source time zone."); }
        catch (InvalidTimeZoneException) { throw new ArgumentException("Unknown source time zone."); }

        var records = batch.Records ?? [];
        var codes = records.Select(record => record.EmpCode?.Trim() ?? string.Empty)
            .Where(code => code.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var resolved = await organization.ResolveBiometricEmployeesAsync(companyId, codes, ct);
        var imported = 0;
        var skipped = 0;
        var matched = 0;
        var unmatched = 0;
        var seen = new HashSet<(string SourceSystem, string SourceInstance, string TransactionId)>();
        var importedAtUtc = clock.GetUtcNow().UtcDateTime;
        var pending = new List<RawAttendanceTransaction>();

        foreach (var record in records)
        {
            var sourceTransactionId = record.SourceTransactionId?.Trim();
            if (string.IsNullOrWhiteSpace(sourceTransactionId))
                throw new ArgumentException("Source transaction ID is required.");
            if (sourceTransactionId.Length > 100)
                throw new ArgumentException("Source transaction ID must be at most 100 characters.");
            var empCode = record.EmpCode?.Trim();
            if (string.IsNullOrWhiteSpace(empCode))
                throw new ArgumentException("Employee biometric code is required.");
            if (!seen.Add((sourceSystem, sourceInstance, sourceTransactionId)))
            {
                skipped++;
                continue;
            }
            if (await repository.ExistsAsync(companyId, sourceSystem, sourceInstance, sourceTransactionId, ct))
            {
                skipped++;
                continue;
            }

            DateTime punchTime;
            DateTime punchTimeUtc;
            try
            {
                punchTime = DateTime.SpecifyKind(record.PunchTime, DateTimeKind.Unspecified);
                punchTimeUtc = TimeZoneInfo.ConvertTimeToUtc(punchTime, zone);
            }
            catch (ArgumentException)
            {
                throw new ArgumentException("Punch time is invalid in the source time zone.");
            }

            var transaction = new RawAttendanceTransaction
            {
                CompanyId = companyId,
                SourceRecordId = record.SourceRecordId,
                EmpCode = empCode,
                PunchTime = punchTime,
                PunchState = record.PunchState,
                VerifyType = record.VerifyType,
                WorkCode = record.WorkCode,
                TerminalSn = record.TerminalSn,
                TerminalAlias = record.TerminalAlias,
                AreaAlias = record.AreaAlias,
                UploadTime = record.UploadTime is DateTime upload
                    ? DateTime.SpecifyKind(upload, DateTimeKind.Unspecified) : null,
                SourceSystem = sourceSystem,
                SourceInstance = sourceInstance,
                SourceTransactionId = sourceTransactionId,
                SourceTimeZoneId = timeZoneId,
                PunchTimeUtc = punchTimeUtc,
                ImportedAtUtc = importedAtUtc,
                EmployeeId = resolved.TryGetValue(empCode, out var employeeId) ? employeeId : null
            };
            transaction.Validate();
            repository.Add(transaction);
            pending.Add(transaction);
            imported++;
            if (transaction.EmployeeId.HasValue) matched++; else unmatched++;
        }

        if (pending.Count > 0) await repository.SaveAsync(ct);
        return new RawAttendanceImportResult(imported, skipped, matched, unmatched);
    }

    private static string ValidateSourceField(string? value, int maxLength, string fieldName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException($"{fieldName} is required.");
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{fieldName} must be at most {maxLength} characters.");
        return normalized;
    }
}
