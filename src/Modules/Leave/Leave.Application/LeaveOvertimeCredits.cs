using Leave.Domain;
using Organization.Application.Interfaces;

namespace Leave.Application;

public enum LeaveOvertimeClosure { Reverse, Expire, Reconcile }
public sealed record LeaveOvertimeCredit(Guid CompanyId, Guid EmployeeId, Guid LeaveTypeId, Guid SourceId, Guid PolicyRevisionId,
    decimal Days, DateOnly EffectiveDate, DateOnly ExpiresOn, string Reason);
public sealed record LeaveOvertimeCreditResult(Guid LedgerEntryId, DateOnly ExpiresOn, bool RequiresReconciliation);

/// <summary>Leave-owned ledger operations for an already authorized overtime disposition.</summary>
public interface ILeaveOvertimeCredits
{
    Task<LeaveOvertimeCreditResult> CreditAsync(LeaveOvertimeCredit input, CancellationToken ct);
    Task<LeaveOvertimeCreditResult> CloseAsync(Guid company, Guid source, LeaveOvertimeClosure closure,
        string reason, decimal? reconciledDays, CancellationToken ct);
}

public sealed class LeaveOvertimeCreditService(ICompanyContext companies, ILeaveBalanceRepository balances, ILeavePolicyRepository policies)
    : ILeaveOvertimeCredits
{
    public Task<LeaveOvertimeCreditResult> CreditAsync(LeaveOvertimeCredit input, CancellationToken ct)
    {
        RequireCompany(input.CompanyId);
        return balances.WriteAsync(input.CompanyId, LeaveWriteResources.Balances, async () =>
        {
            var key = Key(input.SourceId, "credit");
            var prior = await balances.FindEntryByKeyAsync(input.CompanyId, key, ct);
            if (prior is not null)
            {
                if (prior.EmployeeId != input.EmployeeId || prior.LeaveTypeId != input.LeaveTypeId || prior.OvertimePolicyId != input.PolicyRevisionId ||
                    prior.AdjustedDelta != input.Days || prior.EffectiveDate != input.EffectiveDate)
                    throw new InvalidOperationException("The overtime source belongs to a different Leave credit.");
                return Result(prior);
            }

            var type = await policies.GetTypeAsync(input.CompanyId, input.LeaveTypeId, false, ct);
            if (type is not { IsActive: true, RequiresBalance: true })
                throw new ArgumentException("The selected Leave entitlement is unavailable for CTO.");
            var period = (await balances.ListPeriodsAsync(input.CompanyId, input.LeaveTypeId, ct))
                .SingleOrDefault(x => x.StartDate <= input.EffectiveDate && x.EndDate >= input.EffectiveDate)
                ?? throw new ArgumentException("Configure a Leave period that covers the CTO credit date.");
            var account = await balances.GetAccountAsync(input.CompanyId, input.EmployeeId, input.LeaveTypeId, period.Id, true, ct);
            if (account is null)
            {
                account = new LeaveAccount
                {
                    CompanyId = input.CompanyId, EmployeeId = input.EmployeeId, LeaveTypeId = input.LeaveTypeId, LeavePeriodId = period.Id
                };
                balances.AddAccount(account);
            }
            var expiry = period.EndDate < input.ExpiresOn ? period.EndDate : input.ExpiresOn;
            var ledger = LeaveLedgerEntry.ForOvertime(account, input.SourceId, input.PolicyRevisionId, input.Days,
                input.EffectiveDate, expiry, LeaveLedgerEntryType.OvertimeCredit, input.Reason, key);
            balances.AddEntry(ledger);
            return Result(ledger);
        }, ct);
    }

    public Task<LeaveOvertimeCreditResult> CloseAsync(Guid company, Guid source, LeaveOvertimeClosure closure,
        string reason, decimal? reconciledDays, CancellationToken ct)
    {
        RequireCompany(company);
        return balances.WriteAsync(company, LeaveWriteResources.Balances, async () =>
        {
            var key = Key(source, "close");
            var prior = await balances.FindEntryByKeyAsync(company, key, ct);
            var type = closure switch
            {
                LeaveOvertimeClosure.Reverse => LeaveLedgerEntryType.OvertimeReversal,
                LeaveOvertimeClosure.Expire => LeaveLedgerEntryType.OvertimeExpiration,
                LeaveOvertimeClosure.Reconcile => LeaveLedgerEntryType.OvertimeReconciliation,
                _ => throw new ArgumentException("Unknown credit closure.")
            };
            if (prior is not null)
            {
                if (prior.EntryType != type || closure == LeaveOvertimeClosure.Reconcile &&
                    (-prior.AdjustedDelta != reconciledDays || prior.Reason != reason))
                    throw new InvalidOperationException("The CTO credit is already closed by a different ledger operation.");
                return Result(prior);
            }
            var credit = await balances.FindEntryByKeyAsync(company, Key(source, "credit"), ct);
            if (credit is null && closure == LeaveOvertimeClosure.Reverse) return new LeaveOvertimeCreditResult(Guid.Empty, default, false);
            if (credit is null) throw new KeyNotFoundException("CTO credit not found in the Leave ledger.");
            var account = await balances.GetAccountAsync(company, credit.EmployeeId, credit.LeaveTypeId, credit.LeavePeriodId, true, ct)
                ?? throw new KeyNotFoundException("CTO Leave balance not found.");
            if (closure != LeaveOvertimeClosure.Reconcile &&
                (account.ReservedDays > 0 || account.ConsumedDays > 0 || account.AvailableDays < credit.AdjustedDelta))
                return Result(credit) with { RequiresReconciliation = true };
            var days = closure == LeaveOvertimeClosure.Reconcile ? reconciledDays ?? throw new ArgumentException("Enter the remaining days to remove.")
                : credit.AdjustedDelta;
            if (days < 0 || days > credit.AdjustedDelta || days > account.AvailableDays)
                throw new ArgumentException("The reconciled debit exceeds the available balance or the original credit.");
            var entry = LeaveLedgerEntry.ForOvertime(account, source, credit.OvertimePolicyId!.Value, -days,
                credit.EffectiveDate!.Value, credit.ExpiresOn!.Value, type, reason, key);
            balances.AddEntry(entry);
            return Result(entry);
        }, ct);
    }

    private void RequireCompany(Guid company)
    {
        if (companies.CompanyId != company || !companies.CanReadCompany(company)) throw new UnauthorizedAccessException();
    }

    private static string Key(Guid source, string operation) => $"overtime:{operation}:{source:N}";
    private static LeaveOvertimeCreditResult Result(LeaveLedgerEntry row) => new(row.Id, row.ExpiresOn!.Value, false);
}
