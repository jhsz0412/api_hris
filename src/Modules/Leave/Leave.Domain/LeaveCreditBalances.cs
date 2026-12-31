namespace Leave.Domain;

public sealed record LeaveCreditRemainder(Guid CreditId, DateOnly? ExpiresOn, decimal Days, bool IsCto);

public static class LeaveCreditBalances
{
    public static LeaveCreditRemainder[] Expiring(LeaveAccount account, IReadOnlyCollection<LeaveLedgerEntry> entries) =>
        Remaining(account, entries).Where(item => !item.IsCto && item.ExpiresOn.HasValue).ToArray();

    public static LeaveCreditRemainder[] Remaining(LeaveAccount account, IReadOnlyCollection<LeaveLedgerEntry> entries, bool includeReservations = true)
    {
        var removed = entries.Where(entry => entry.EntryType == LeaveLedgerEntryType.Expiration && entry.RelatedCreditId.HasValue)
            .GroupBy(entry => entry.RelatedCreditId!.Value)
            .ToDictionary(group => group.Key, group => -group.Sum(entry => entry.AdjustedDelta));
        var closedCto = entries.Where(entry => entry.OvertimeSourceId.HasValue && entry.AdjustedDelta < 0)
            .GroupBy(entry => entry.OvertimeSourceId!.Value)
            .ToDictionary(group => group.Key, group => -group.Sum(entry => entry.AdjustedDelta));
        // Allocate use and manual deductions in posting order, after source-specific expirations and CTO closures.
        var reserved = includeReservations ? account.ReservedDays : 0;
        var debit = account.ConsumedDays + reserved - entries
            .Where(entry => entry.OvertimeSourceId is null && entry.EntryType != LeaveLedgerEntryType.Expiration && entry.AdjustedDelta < 0)
            .Sum(entry => entry.AdjustedDelta);
        var available = account.AvailableDays + account.ReservedDays - reserved;
        var result = new List<LeaveCreditRemainder>();
        foreach (var credit in entries.Where(entry => entry.GrantedDelta + entry.AdjustedDelta > 0)
            .OrderBy(entry => entry.CreatedAtUtc).ThenBy(entry => entry.Id))
        {
            var deduction = credit.OvertimeSourceId is Guid source ? closedCto.GetValueOrDefault(source) : removed.GetValueOrDefault(credit.Id);
            var amount = Math.Max(0, credit.GrantedDelta + credit.AdjustedDelta - deduction);
            var used = Math.Min(debit, amount);
            debit -= used;
            var remaining = Math.Min(available, amount - used);
            available -= remaining;
            if (remaining > 0)
                result.Add(new(credit.Id, credit.ExpiresOn, remaining, credit.OvertimeSourceId.HasValue));
        }
        return [.. result];
    }

    public static DateOnly? Expiry(LeaveType type, DateOnly effective) =>
        type.CreditExpirationDays is int days
            ? DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, effective.DayNumber + days))
            : null;
}
