using System.Text.Json;

namespace Overtime.Domain;

public enum OvertimeVerificationOutcome { Verified, PartiallyVerified, NotPerformed, RequiresReview }

public sealed record OvertimePunchReference(string Source, string Instance, string TransactionId);
public sealed record OvertimeVerificationSnapshot(OvertimeEmployment Employment, string TimeZone, Guid? PolicyId, OvertimeRules? PolicyRules,
    OvertimeWindow? Actual, int BreakMinutes, int ActualMinutes, OvertimeAuthorization? Authorization, OvertimeSegment[] Segments,
    OvertimeEvidence[] Documents, OvertimePunchReference[] Punches, string[] ReviewIssues);

public sealed class OvertimeVerificationRevision
{
    public Guid CompanyId { get; init; }
    public Guid RecordId { get; init; }
    public int Version { get; init; }
    public Guid? RequestId { get; init; }
    public Guid EmployeeId { get; init; }
    public DateOnly WorkDate { get; init; }
    public DateTimeOffset? StartsAt { get; init; }
    public DateTimeOffset? EndsAt { get; init; }
    public int VerifiedMinutes { get; init; }
    public OvertimeVerificationOutcome Outcome { get; init; }
    public string SnapshotJson { get; init; } = "";
    public string Remarks { get; init; } = "";
    public Guid OperationId { get; init; }
    public string OperationFingerprint { get; init; } = "";
    public Guid ActorUserId { get; init; }
    public DateTimeOffset RecordedAt { get; init; }

    public OvertimeVerificationSnapshot Snapshot() => JsonSerializer.Deserialize<OvertimeVerificationSnapshot>(SnapshotJson)!;
}
