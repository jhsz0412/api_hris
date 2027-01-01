using Timekeeping.Domain;

namespace Timekeeping.Application;

public static class TimekeepingPermissions
{
    public const string AttendanceRead = "timekeeping.attendance.read";
}

public sealed record TimekeepingActor(Guid CompanyId, Guid UserId, Guid? EmployeeId);

public interface ITimekeepingAccess
{
    TimekeepingActor RequireAttendanceRead();
}

public sealed class RawAttendanceQuery
{
    public const int MaximumPageSize = 100;

    public Guid? EmployeeId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;

    public void Validate()
    {
        if (Page < 1) throw new ArgumentException("Page must be at least 1.");
        if (PageSize is < 1 or > MaximumPageSize)
            throw new ArgumentException($"Page size must be between 1 and {MaximumPageSize}.");
        if (FromDate is DateOnly from && ToDate is DateOnly to && from > to)
            throw new ArgumentException("From date cannot be after to date.");
    }
}

public sealed record RawAttendanceEmployeeOption(Guid Id, string EmployeeNumber, string Name, string? BiometricsId);

public sealed record RawAttendanceOptionsResponse(RawAttendanceEmployeeOption[] Employees, string TimeZoneId);

public sealed record RawAttendanceLogResponse(
    Guid CompanyId,
    string SourceSystem,
    string SourceInstance,
    string SourceTransactionId,
    long? SourceRecordId,
    Guid? EmployeeId,
    string? EmployeeNumber,
    string? EmployeeName,
    string BiometricId,
    DateTime PunchTime,
    DateTime PunchTimeUtc,
    string SourceTimeZoneId,
    string PunchState,
    string? VerifyType,
    string? WorkCode,
    string? TerminalSn,
    string? TerminalAlias,
    string? AreaAlias,
    DateTime? UploadTime,
    DateTime ImportedAtUtc,
    bool IsSimulated);

public sealed record RawAttendancePageResponse(RawAttendanceLogResponse[] Items, int Total, int Page, int PageSize);

public sealed record RawAttendanceSourceRecord(
    long? SourceRecordId,
    string EmpCode,
    DateTime PunchTime,
    string PunchState,
    string? VerifyType,
    string? WorkCode,
    string? TerminalSn,
    string? TerminalAlias,
    string? AreaAlias,
    DateTime? UploadTime,
    string SourceTransactionId);

public sealed record RawAttendanceSourceBatch(
    string SourceSystem,
    string SourceInstance,
    string SourceTimeZoneId,
    RawAttendanceSourceRecord[] Records);

// Future ZKBioTime integration implements this contract. The initial implementation
// reads the local temporary time_in_out table.
public interface IRawAttendanceSource
{
    Task<RawAttendanceSourceBatch[]> ReadAsync(Guid companyId, CancellationToken ct);
}

public sealed record RawAttendanceImportResult(int Imported, int Skipped, int Matched, int Unmatched);

public sealed record RawAttendanceReadRequest(
    Guid CompanyId,
    Guid? EmployeeId,
    Guid[]? AllowedEmployeeIds,
    DateOnly? FromDate,
    DateOnly? ToDate,
    int Page,
    int PageSize);

public sealed record RawAttendanceStoredRow(
    RawAttendanceTransaction Transaction,
    string? EmployeeNumber,
    string? EmployeeName);

public sealed record RawAttendanceReadResult(RawAttendanceStoredRow[] Items, int Total);

public interface IRawAttendanceRepository
{
    Task<HashSet<string>> ExistingTransactionIdsAsync(Guid companyId, string sourceSystem, string sourceInstance,
        string[] transactionIds, CancellationToken ct);
    void Add(RawAttendanceTransaction transaction);
    Task SaveAsync(CancellationToken ct);
    Task<RawAttendanceReadResult> ReadAsync(RawAttendanceReadRequest request, CancellationToken ct);
}
