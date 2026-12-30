using Overtime.Domain;

namespace Overtime.Application;

public sealed class OvertimeCtoProcessor(IOvertimeStore store, IOvertimeCtoLedger ledger, IOvertimeRequestDirectory directory, TimeProvider clock)
{
    public Task ProcessAsync(Guid company, Guid verification, Guid disposition, CancellationToken ct) => store.WriteAsync(company, async () =>
    {
        var record = (await store.CompensationHistoryAsync(company, verification, ct)).LastOrDefault(x => x.Id == disposition);
        if (record is null || record.Kind != OvertimeCompensationKind.Cto || record.ExpiresOn is not DateOnly expiry) return false;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await directory.TimeZoneAsync(company, ct));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        OvertimeCtoResult result;
        OvertimeCompensationStatus status;
        string reason;
        switch (record.Status)
        {
            case OvertimeCompensationStatus.Pending:
                result = await ledger.CreditAsync(record.Id, record.Snapshot(), expiry, record.Remarks, ct);
                status = OvertimeCompensationStatus.Credited;
                reason = "CTO posted to the Leave ledger.";
                break;
            case OvertimeCompensationStatus.ReversalPending:
                result = await ledger.CloseAsync(company, record.Id, OvertimeCtoClosure.Reverse, record.Remarks, null, ct);
                status = OvertimeCompensationStatus.Reversed;
                reason = result.LedgerEntryId == Guid.Empty ? "CTO disposition cancelled before posting." : "CTO credit reversed in the Leave ledger.";
                break;
            case OvertimeCompensationStatus.Credited when expiry < today:
                result = await ledger.CloseAsync(company, record.Id, OvertimeCtoClosure.Expire, "Overtime CTO credit expired.", null, ct);
                status = OvertimeCompensationStatus.Expired;
                reason = "CTO credit expired in the Leave ledger.";
                break;
            default: return false;
        }
        if (result.RequiresReconciliation)
        {
            status = OvertimeCompensationStatus.RequiresReconciliation;
            reason = "The credit could not be closed automatically because the Leave balance was used, reserved, or adjusted. Reconcile the unused balance in Leave.";
        }
        OvertimeCompensationService.Append(store, clock, record, status, Guid.NewGuid(), "", null, reason, record.Reference,
            result.LedgerEntryId == Guid.Empty ? null : result);
        return true;
    }, ct);
}
