using System.Text.Json;

namespace Overtime.Domain;

public enum OvertimeCompensationKind { Payroll, Cto }
public enum OvertimeCompensationStatus
{
    Pending, HandedOff, Settled, Reversed, Credited, ReversalPending, Expired, RequiresReconciliation, Reconciled
}

public sealed record OvertimeCompensationSnapshot(Guid CompanyId, Guid EmployeeId, Guid VerificationId, int VerificationVersion,
    Guid? RequestId, Guid PolicyRevisionId, DateOnly WorkDate, int EligibleMinutes, OvertimeSegment[] Segments,
    DateOnly EffectiveDate, OvertimeCtoRules? Conversion, decimal? CtoDays, string? CtoAuthorizationReference);

public sealed class OvertimeCompensationRevision
{
    public Guid CompanyId { get; init; }
    public Guid Id { get; init; }
    public Guid VerificationId { get; init; }
    public int VerificationVersion { get; init; }
    public int Version { get; init; }
    public Guid EmployeeId { get; init; }
    public DateOnly WorkDate { get; init; }
    public OvertimeCompensationKind Kind { get; init; }
    public OvertimeCompensationStatus Status { get; init; }
    public DateOnly? ExpiresOn { get; init; }
    public Guid? LeaveLedgerEntryId { get; init; }
    public string SnapshotJson { get; init; } = "";
    public string? Reference { get; init; }
    public string Remarks { get; init; } = "";
    public Guid OperationId { get; init; }
    public string Fingerprint { get; init; } = "";
    public Guid? ActorUserId { get; init; }
    public DateTimeOffset RecordedAt { get; init; }

    public OvertimeCompensationSnapshot Snapshot() => JsonSerializer.Deserialize<OvertimeCompensationSnapshot>(SnapshotJson)!;
}
