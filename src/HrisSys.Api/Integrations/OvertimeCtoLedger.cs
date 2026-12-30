using Leave.Application;
using Overtime.Application;
using Overtime.Domain;

namespace HrisSys.Api.Integrations;

internal sealed class OvertimeCtoLedger(ILeaveOvertimeCredits credits) : IOvertimeCtoLedger
{
    public async Task<OvertimeCtoResult> CreditAsync(Guid sourceId, OvertimeCompensationSnapshot snapshot, DateOnly expiry, string reason, CancellationToken ct)
    {
        var conversion = snapshot.Conversion ?? throw new InvalidOperationException("A CTO conversion policy is required.");
        var days = snapshot.CtoDays ?? throw new InvalidOperationException("The CTO day conversion is missing.");
        var result = await credits.CreditAsync(new(snapshot.CompanyId, snapshot.EmployeeId, conversion.LeaveTypeId, sourceId,
            snapshot.PolicyRevisionId, days, snapshot.EffectiveDate, expiry, reason), ct);
        return new(result.LedgerEntryId, result.ExpiresOn, result.RequiresReconciliation);
    }

    public async Task<OvertimeCtoResult> CloseAsync(Guid company, Guid sourceId, OvertimeCtoClosure closure, string reason,
        decimal? remainingDays, CancellationToken ct)
    {
        var action = closure switch
        {
            OvertimeCtoClosure.Reverse => LeaveOvertimeClosure.Reverse,
            OvertimeCtoClosure.Expire => LeaveOvertimeClosure.Expire,
            OvertimeCtoClosure.Reconcile => LeaveOvertimeClosure.Reconcile,
            _ => throw new ArgumentException("Unknown Leave ledger action.")
        };
        var result = await credits.CloseAsync(company, sourceId, action, reason, remainingDays, ct);
        return new(result.LedgerEntryId, result.ExpiresOn, result.RequiresReconciliation);
    }
}
