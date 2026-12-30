using System.Security.Cryptography;
using System.Text.Json;
using Overtime.Domain;

namespace Overtime.Application;

public static partial class OvertimePermissions
{
    public const string CompensationRead = "overtime.compensation.read";
    public const string CompensationManage = "overtime.compensation.manage";
    public const string PayrollManage = "overtime.payroll.manage";
    public const string CtoReconcile = "overtime.cto.reconcile";
}

public enum OvertimeCompensationAction { HandOff, ConfirmSettlement, Reverse, ReconcileCto }

public sealed record PrepareOvertimeCompensation(Guid OperationId, int VerificationVersion, OvertimeCompensationKind Kind,
    string Remarks, string? AuthorizationReference);
public sealed record UpdateOvertimeCompensation(Guid OperationId, int Version, OvertimeCompensationAction Action, string Remarks,
    string? Reference, decimal? RemainingCtoDays);
public sealed record OvertimeCompensationView(Guid Id, int Version, OvertimeCompensationKind Kind, OvertimeCompensationStatus Status,
    OvertimeCompensationSnapshot Source, DateOnly? ExpiresOn, Guid? LeaveLedgerEntryId, string? Reference, string Remarks, DateTimeOffset RecordedAt);
public sealed record OvertimePayHandoff(int SchemaVersion, Guid HandoffId, int Version, Guid CompanyId, Guid EmployeeId,
    DateOnly WorkDate, DateOnly EffectiveDate, Guid PolicyRevisionId, Guid VerificationId, int VerificationVersion,
    Guid? RequestId, int EligibleMinutes, OvertimeSegment[] CalendarSegments, OvertimeCompensationStatus Status, string? Reference);

public enum OvertimeCtoClosure { Reverse, Expire, Reconcile }
public sealed record OvertimeCtoResult(Guid LedgerEntryId, DateOnly ExpiresOn, bool RequiresReconciliation);
public interface IOvertimeCtoLedger
{
    Task<OvertimeCtoResult> CreditAsync(Guid sourceId, OvertimeCompensationSnapshot snapshot, DateOnly expiry, string reason, CancellationToken ct);
    Task<OvertimeCtoResult> CloseAsync(Guid company, Guid sourceId, OvertimeCtoClosure closure, string reason, decimal? remainingDays, CancellationToken ct);
}

public partial interface IOvertimeStore
{
    Task<OvertimeCompensationRevision[]> CompensationHistoryAsync(Guid company, Guid verification, CancellationToken ct);
    Task<OvertimeCompensationRevision[]> PendingPayrollAsync(Guid company, Guid[] employees, int offset, CancellationToken ct);
    void Add(OvertimeCompensationRevision revision);
}

public sealed class OvertimeCompensationService(IOvertimeAccess access, IOvertimeStore store, IOvertimeRequestDirectory directory,
    IOvertimeCtoLedger cto, TimeProvider clock)
{
    public async Task<OvertimeCompensationView[]> HistoryAsync(Guid verification, CancellationToken ct)
    {
        var actor = access.Require(OvertimePermissions.CompensationRead, false);
        var row = await RequireVerificationAsync(actor, verification, OvertimePermissions.CompensationRead, ct);
        return (await store.CompensationHistoryAsync(actor.CompanyId, row.RecordId, ct)).Select(View).ToArray();
    }

    public async Task<OvertimePayHandoff[]> PendingPayrollAsync(int offset, CancellationToken ct)
    {
        if (offset < 0) throw new ArgumentException("Select a valid page offset.");
        var actor = access.Require(OvertimePermissions.PayrollManage, false);
        var employees = await directory.VisibleAsync(actor, OvertimePermissions.PayrollManage, ct);
        var rows = await store.PendingPayrollAsync(actor.CompanyId, employees.Select(x => x.Id).ToArray(), offset, ct);
        return rows.Select(row =>
        {
            var source = row.Snapshot();
            return new OvertimePayHandoff(1, row.Id, row.Version, actor.CompanyId, row.EmployeeId, row.WorkDate, source.EffectiveDate,
                source.PolicyRevisionId, source.VerificationId, source.VerificationVersion, source.RequestId, source.EligibleMinutes,
                source.Segments, row.Status, row.Reference);
        }).ToArray();
    }

    public Task<OvertimeCompensationView> PrepareAsync(Guid verification, PrepareOvertimeCompensation input, CancellationToken ct)
    {
        if (input.OperationId == Guid.Empty || !Enum.IsDefined(input.Kind)) throw new ArgumentException("Select a compensation path and operation ID.");
        var actor = access.Require(OvertimePermissions.CompensationManage, true);
        return store.WriteAsync(actor.CompanyId, async () =>
        {
            var row = await RequireVerificationAsync(actor, verification, OvertimePermissions.CompensationManage, ct);
            var history = await store.CompensationHistoryAsync(actor.CompanyId, verification, ct);
            var fingerprint = Fingerprint(input);
            var replay = Replay(history, actor, input.OperationId, fingerprint);
            if (replay is not null) return View(replay);
            if (row.Version != input.VerificationVersion || row.VerifiedMinutes <= 0 ||
                row.Outcome is not (OvertimeVerificationOutcome.Verified or OvertimeVerificationOutcome.PartiallyVerified))
                throw new InvalidOperationException("Compensation requires the latest verified actual overtime.");
            if (Blocking(history)) throw new InvalidOperationException("These verified minutes already have a compensation disposition.");
            var snapshot = row.Snapshot();
            var policyId = snapshot.PolicyId ?? throw new InvalidOperationException("A published policy is required for compensation.");
            var conversion = input.Kind == OvertimeCompensationKind.Cto ? snapshot.PolicyRules?.Cto : null;
            if (input.Kind == OvertimeCompensationKind.Payroll && snapshot.PolicyRules?.AllowPaidOvertime != true)
                throw new InvalidOperationException("The snapshotted policy does not authorize paid overtime.");
            if (input.Kind == OvertimeCompensationKind.Cto && conversion is null)
                throw new InvalidOperationException("The snapshotted policy does not authorize CTO.");

            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(snapshot.TimeZone)).DateTime);
            var remarks = Required(input.Remarks, "compensation reason", 500);
            var reference = conversion is null ? null : Required(input.AuthorizationReference, "verified CTO authorization reference", 250);
            decimal? days = null;
            if (conversion is not null)
            {
                var creditMinutes = Math.Min(conversion.MaximumCreditMinutes,
                    (int)((long)row.VerifiedMinutes * conversion.CreditMinutes / conversion.OvertimeMinutes));
                days = decimal.Floor(100m * creditMinutes / conversion.MinutesPerLeaveDay) / 100m;
                if (days <= 0) throw new InvalidOperationException("The conversion produces less than the minimum Leave ledger unit.");
                if (creditMinutes < (long)row.VerifiedMinutes * conversion.CreditMinutes / conversion.OvertimeMinutes)
                    throw new InvalidOperationException("This verification exceeds the CTO credit limit. Review the disposition before continuing.");
            }

            var entry = new OvertimeCompensationRevision
            {
                CompanyId = actor.CompanyId, EmployeeId = row.EmployeeId, Id = Guid.NewGuid(), VerificationId = verification,
                VerificationVersion = row.Version, WorkDate = row.WorkDate, Version = 1, Kind = input.Kind,
                Status = OvertimeCompensationStatus.Pending, ExpiresOn = conversion is null ? null : date.AddDays(conversion.ExpiresAfterDays),
                SnapshotJson = JsonSerializer.Serialize(new OvertimeCompensationSnapshot(actor.CompanyId, row.EmployeeId, row.RecordId,
                    row.Version, row.RequestId, policyId, row.WorkDate, row.VerifiedMinutes, snapshot.Segments, date, conversion, days, reference)),
                OperationId = input.OperationId, Fingerprint = fingerprint, Remarks = remarks, ActorUserId = actor.UserId, RecordedAt = clock.GetUtcNow()
            };
            store.Add(entry);
            return View(entry);
        }, ct);
    }

    public Task<OvertimeCompensationView> ChangeAsync(Guid verification, Guid disposition, UpdateOvertimeCompensation input, CancellationToken ct)
    {
        if (input.OperationId == Guid.Empty || !Enum.IsDefined(input.Action)) throw new ArgumentException("Select a compensation action and operation ID.");
        var permission = input.Action switch
        {
            OvertimeCompensationAction.HandOff or OvertimeCompensationAction.ConfirmSettlement => OvertimePermissions.PayrollManage,
            OvertimeCompensationAction.ReconcileCto => OvertimePermissions.CtoReconcile,
            _ => OvertimePermissions.CompensationManage
        };
        var actor = access.Require(permission, true);
        return store.WriteAsync(actor.CompanyId, async () =>
        {
            await RequireVerificationAsync(actor, verification, permission, ct);
            var history = await store.CompensationHistoryAsync(actor.CompanyId, verification, ct);
            var record = history.LastOrDefault(x => x.Id == disposition) ?? throw new KeyNotFoundException("Compensation disposition not found.");
            var fingerprint = Fingerprint(new { disposition, input });
            var replay = Replay(history, actor, input.OperationId, fingerprint);
            if (replay is not null) return View(replay);
            if (record.Version != input.Version) throw new InvalidOperationException("The compensation status changed. Reload and retry.");
            var remarks = Required(input.Remarks, "compensation reason", 500);
            var reference = string.IsNullOrWhiteSpace(input.Reference) ? null : Required(input.Reference, "reference", 200);
            OvertimeCtoResult? closure = null;
            var next = (record.Kind, input.Action, record.Status) switch
            {
                (OvertimeCompensationKind.Payroll, OvertimeCompensationAction.HandOff, OvertimeCompensationStatus.Pending) => OvertimeCompensationStatus.HandedOff,
                (OvertimeCompensationKind.Payroll, OvertimeCompensationAction.ConfirmSettlement, OvertimeCompensationStatus.HandedOff) => OvertimeCompensationStatus.Settled,
                (OvertimeCompensationKind.Payroll, OvertimeCompensationAction.Reverse, OvertimeCompensationStatus.Pending or OvertimeCompensationStatus.HandedOff
                    or OvertimeCompensationStatus.Settled) => OvertimeCompensationStatus.Reversed,
                (OvertimeCompensationKind.Cto, OvertimeCompensationAction.Reverse, OvertimeCompensationStatus.Pending or
                    OvertimeCompensationStatus.Credited) => OvertimeCompensationStatus.ReversalPending,
                (OvertimeCompensationKind.Cto, OvertimeCompensationAction.ReconcileCto, OvertimeCompensationStatus.RequiresReconciliation) => OvertimeCompensationStatus.Reconciled,
                _ => throw new InvalidOperationException("The requested action is not available for this compensation state.")
            };
            if (record.Kind == OvertimeCompensationKind.Payroll && record.Status != OvertimeCompensationStatus.Pending ||
                next == OvertimeCompensationStatus.HandedOff || next == OvertimeCompensationStatus.Reconciled)
                reference = Required(reference, "confirmed external reference", 200);
            if (record.Kind == OvertimeCompensationKind.Payroll && input.Action == OvertimeCompensationAction.Reverse &&
                record.Status != OvertimeCompensationStatus.Pending)
            {
                var finance = access.Require(OvertimePermissions.PayrollManage, true);
                await RequireVerificationAsync(finance, verification, OvertimePermissions.PayrollManage, ct);
            }
            if (next == OvertimeCompensationStatus.Reconciled)
                closure = await cto.CloseAsync(actor.CompanyId, record.Id, OvertimeCtoClosure.Reconcile,
                    Required($"{reference}: {remarks}", "reconciliation explanation", 500), input.RemainingCtoDays, ct);
            var revision = Append(store, clock, record, next, input.OperationId, fingerprint, actor.UserId, remarks, reference, closure);
            return View(revision);
        }, ct);
    }

    internal static bool Blocking(OvertimeCompensationRevision[] history) => history.GroupBy(x => x.Id)
        .Any(x => x.MaxBy(row => row.Version)?.Status != OvertimeCompensationStatus.Reversed);

    private async Task<OvertimeVerificationRevision> RequireVerificationAsync(OvertimeActor actor, Guid verification, string permission, CancellationToken ct)
    {
        var last = (await store.VerificationHistoryAsync(actor.CompanyId, verification, ct)).LastOrDefault();
        if (last is null || !(await directory.VisibleAsync(actor, permission, ct)).Any(x => x.Id == last.EmployeeId))
            throw new KeyNotFoundException("Overtime verification not found.");
        return last;
    }

    internal static OvertimeCompensationRevision Append(IOvertimeStore store, TimeProvider clock, OvertimeCompensationRevision source,
        OvertimeCompensationStatus status, Guid operation, string fingerprint, Guid? actor, string remarks, string? reference, OvertimeCtoResult? result = null)
    {
        var entry = new OvertimeCompensationRevision
        {
            CompanyId = source.CompanyId, Id = source.Id, EmployeeId = source.EmployeeId, WorkDate = source.WorkDate,
            VerificationId = source.VerificationId, VerificationVersion = source.VerificationVersion, Version = source.Version + 1,
            Kind = source.Kind, Status = status, SnapshotJson = source.SnapshotJson, ExpiresOn = result?.ExpiresOn ?? source.ExpiresOn,
            LeaveLedgerEntryId = result?.LedgerEntryId ?? source.LeaveLedgerEntryId, Reference = reference,
            Remarks = remarks, OperationId = operation, Fingerprint = fingerprint, ActorUserId = actor, RecordedAt = clock.GetUtcNow()
        };
        store.Add(entry);
        return entry;
    }

    private static OvertimeCompensationRevision? Replay(OvertimeCompensationRevision[] history, OvertimeActor actor, Guid key, string fingerprint)
    {
        var prior = history.SingleOrDefault(x => x.OperationId == key);
        if (prior is not null && (prior.Fingerprint != fingerprint || prior.ActorUserId != actor.UserId))
            throw new InvalidOperationException("The operation ID belongs to a different compensation action.");
        return prior;
    }

    private static OvertimeCompensationView View(OvertimeCompensationRevision row)
    {
        var source = row.Snapshot();
        return new(row.Id, row.Version, row.Kind, row.Status,
            source with { Conversion = source.Conversion is null ? null : source.Conversion with { AuthorizationReference = "" }, CtoAuthorizationReference = null },
            row.ExpiresOn, row.LeaveLedgerEntryId, row.Reference, row.Remarks, row.RecordedAt);
    }

    internal static string Required(string? value, string field, int maximum) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > maximum
        ? throw new ArgumentException($"Enter a {field} of at most {maximum} characters.") : value.Trim();
    private static string Fingerprint<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
