namespace Timekeeping.Domain;

// Immutable raw punch transaction. Values reflect the source system verbatim except
// for normalized strings and the explicit UTC derived from the source time zone.
public sealed class RawAttendanceTransaction
{
    public Guid CompanyId { get; set; }
    public long? SourceRecordId { get; set; }
    public string EmpCode { get; set; } = string.Empty;
    public DateTime PunchTime { get; set; }
    public string PunchState { get; set; } = string.Empty;
    public string? VerifyType { get; set; }
    public string? WorkCode { get; set; }
    public string? TerminalSn { get; set; }
    public string? TerminalAlias { get; set; }
    public string? AreaAlias { get; set; }
    public DateTime? UploadTime { get; set; }
    public string SourceSystem { get; set; } = string.Empty;
    public string SourceInstance { get; set; } = string.Empty;
    public string SourceTransactionId { get; set; } = string.Empty;
    public string SourceTimeZoneId { get; set; } = string.Empty;
    public DateTime PunchTimeUtc { get; set; }
    public DateTime ImportedAtUtc { get; set; }
    public Guid? EmployeeId { get; set; }

    public void Validate()
    {
        if (CompanyId == Guid.Empty) throw new ArgumentException("Company is required for raw attendance.");
        EmpCode = NormalizeRequired(EmpCode, 50, "Employee biometric code");
        PunchState = NormalizeRequired(PunchState, 20, "Punch state");
        VerifyType = NormalizeOptional(VerifyType, 20, "Verification type");
        WorkCode = NormalizeOptional(WorkCode, 50, "Work code");
        TerminalSn = NormalizeOptional(TerminalSn, 100, "Terminal serial number");
        TerminalAlias = NormalizeOptional(TerminalAlias, 100, "Terminal alias");
        AreaAlias = NormalizeOptional(AreaAlias, 100, "Area alias");
        SourceSystem = NormalizeRequired(SourceSystem, 50, "Source system");
        SourceInstance = NormalizeRequired(SourceInstance, 100, "Source instance");
        SourceTransactionId = NormalizeRequired(SourceTransactionId, 100, "Source transaction ID");
        SourceTimeZoneId = NormalizeRequired(SourceTimeZoneId, 100, "Source time zone");
        if (PunchTime == default) throw new ArgumentException("Punch time is required.");
        if (PunchTimeUtc == default) throw new ArgumentException("Punch time UTC is required.");
        if (ImportedAtUtc == default) throw new ArgumentException("Import timestamp is required.");
        try { TimeZoneInfo.FindSystemTimeZoneById(SourceTimeZoneId); }
        catch (TimeZoneNotFoundException) { throw new ArgumentException("Unknown source time zone."); }
        catch (InvalidTimeZoneException) { throw new ArgumentException("Unknown source time zone."); }
    }

    private static string NormalizeRequired(string? value, int maxLength, string fieldName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException($"{fieldName} is required.");
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{fieldName} must be at most {maxLength} characters.");
        return normalized;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{fieldName} must be at most {maxLength} characters.");
        return normalized;
    }
}
