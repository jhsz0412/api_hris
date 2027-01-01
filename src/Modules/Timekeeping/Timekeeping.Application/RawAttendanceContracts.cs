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

public enum RawPunchKind { TimeIn = 1, TimeOut }
public enum RawMapping { Matched = 1, Unmatched }
public enum RawDataSource { Sample = 1, Real }
public enum RawAttendanceSort { Newest = 0, Oldest, BiometricsId }

public sealed class RawAttendanceQuery
{
    public const int MaximumPageSize = 100;

    public Guid? EmployeeId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
    public Guid? DepartmentId { get; init; }
    public string? Search { get; init; }
    public string? Device { get; init; }
    public RawPunchKind? PunchKind { get; init; }
    public RawMapping? Mapping { get; init; }
    public RawDataSource? DataSource { get; init; }
    public RawAttendanceSort Sort { get; init; }

    public void Validate()
    {
        if (Page < 1) throw new ArgumentException("Page must be at least 1.");
        if (PageSize is < 1 or > MaximumPageSize)
            throw new ArgumentException($"Page size must be between 1 and {MaximumPageSize}.");
        if ((long)(Page - 1) * PageSize > int.MaxValue)
            throw new ArgumentException("Page is outside the supported range.");
        if (FromDate is DateOnly from && ToDate is DateOnly to && from > to)
            throw new ArgumentException("From date cannot be after to date.");
        if (Search?.Length > 150 || Device?.Length > 100 ||
            (PunchKind is { } kind && !Enum.IsDefined(kind)) || (Mapping is { } mapping && !Enum.IsDefined(mapping)) ||
            (DataSource is { } source && !Enum.IsDefined(source)) || !Enum.IsDefined(Sort))
            throw new ArgumentException("Select valid attendance filters.");
    }
}

public sealed record RawAttendanceEmployeeOption(Guid Id, string EmployeeNumber, string Name, string? BiometricsId, Guid? DepartmentId);
public sealed record RawAttendanceDepartment(Guid Id, string Name);
public sealed record RawAttendanceDevice(string Id, string Name);

public sealed record RawAttendanceOptionsResponse(RawAttendanceEmployeeOption[] Employees, string TimeZoneId,
    string CompanyName, RawAttendanceDepartment[] Departments, RawAttendanceDevice[] Devices);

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
    bool IsSimulated,
    string CompanyName,
    string? DepartmentName);

public sealed record RawAttendanceSummary(int TimeIn, int TimeOut, int Unmatched);
public sealed record RawAttendancePageResponse(RawAttendanceLogResponse[] Items, int Total, int Page, int PageSize,
    RawAttendanceSummary Summary);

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

public sealed record RawAttendanceReadResult(RawAttendanceTransaction[] Items, int Total, RawAttendanceSummary Summary);

public interface IRawAttendanceRepository
{
    Task<HashSet<string>> ExistingTransactionIdsAsync(Guid companyId, string sourceSystem, string sourceInstance,
        string[] transactionIds, CancellationToken ct);
    void Add(RawAttendanceTransaction transaction);
    Task SaveAsync(CancellationToken ct);
    Task<RawAttendanceReadResult> ReadAsync(Guid company, Guid[]? visibleEmployees, RawAttendanceQuery filter, CancellationToken ct);
    Task<RawAttendanceDevice[]> DevicesAsync(Guid company, Guid[]? visibleEmployees, CancellationToken ct);
}
