using Leave.Application;
using Leave.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Overtime.Infrastructure;
using Timekeeping.Application;

namespace HrisSys.Api.Integrations;

public sealed record AttendanceCtoTransaction(Guid Id, DateTime PostedAtUtc, Guid? OvertimeReference,
    string Type, decimal? CreditedHours, decimal? UsedHours, decimal? RemainingHours, DateOnly? ExpiresOn, string Status);
public sealed record AttendanceCtoAccount(Guid LeaveTypeId, string LeaveTypeName, Guid PeriodId, DateOnly From, DateOnly To,
    int? MinutesPerDay, decimal AvailableDays, decimal? TotalHours, decimal? ReservedHours, decimal? AvailableHours,
    bool CanFile, AttendanceCtoTransaction[] Transactions);

[ApiController, Route("api/timekeeping/applications/cto")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AttendanceCtoController(ILeaveAccess leaveAccess, ILeavePolicyRepository policies,
    ILeaveBalanceRepository balances, ILeaveCalendarProvider calendar, OvertimeDbContext overtime) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + AttendanceApplicationPermissions.Mine)]
    [Authorize(Policy = "permission:" + LeavePermissions.BalancesRead)]
    public async Task<AttendanceCtoAccount[]> Mine(CancellationToken ct)
    {
        var actor = leaveAccess.RequireCompany(LeavePermissions.BalancesRead, false);
        if (actor.EmployeeId is not Guid employee) return [];
        var today = (await calendar.GetClockAsync(actor.CompanyId, ct)).LocalToday;
        var ledger = await balances.BalanceEntriesAsync(actor.CompanyId, [employee], null, null, ct);
        var sourceIds = ledger.Select(entry => entry.OvertimeSourceId).OfType<Guid>().Distinct().ToArray();
        if (sourceIds.Length == 0) return [];
        var sources = (await overtime.Compensation.AsNoTracking().Where(row => row.CompanyId == actor.CompanyId &&
            row.EmployeeId == employee && sourceIds.Contains(row.Id)).ToArrayAsync(ct)).ToDictionary(row => row.Id, row => row.Snapshot());
        var accounts = await balances.ListAccountsAsync(actor.CompanyId, employee, null, null, ct);
        var types = (await policies.ListTypesAsync(actor.CompanyId, ct)).ToDictionary(row => row.Id);
        var periods = (await balances.ListPeriodsAsync(actor.CompanyId, null, ct)).ToDictionary(row => row.Id);
        var journals = ledger.ToLookup(entry => (entry.LeaveTypeId, entry.LeavePeriodId));
        var output = new List<AttendanceCtoAccount>();
        foreach (var account in accounts)
        {
            var entries = journals[(account.LeaveTypeId, account.LeavePeriodId)].ToArray();
            var credits = entries.Where(entry => entry.EntryType == LeaveLedgerEntryType.OvertimeCredit).ToArray();
            if (credits.Length == 0 || !types.TryGetValue(account.LeaveTypeId, out var type) ||
                !periods.TryGetValue(account.LeavePeriodId, out var period)) continue;

            var units = credits.Select(entry => sources.GetValueOrDefault(entry.OvertimeSourceId!.Value)?.Conversion?.MinutesPerLeaveDay)
                .Distinct().ToArray();
            var unit = units.Length == 1 ? units[0] : null;
            var available = LeaveCreditBalances.Remaining(account, entries)
                .Where(item => item.IsCto && item.ExpiresOn >= today).Sum(item => item.Days);
            var total = LeaveCreditBalances.Remaining(account, entries, includeReservations: false)
                .Where(item => item.IsCto && item.ExpiresOn >= today).Sum(item => item.Days);
            var dedicated = entries.All(entry => entry.OvertimeSourceId.HasValue || entry.GrantedDelta + entry.AdjustedDelta <= 0);
            var running = 0m;
            var transactions = entries.OrderBy(entry => entry.CreatedAtUtc).ThenBy(entry => entry.Id).Select(entry =>
            {
                var source = entry.OvertimeSourceId.HasValue ? sources.GetValueOrDefault(entry.OvertimeSourceId.Value) : null;
                running += entry.GrantedDelta + entry.AdjustedDelta - entry.ReservedDelta - entry.ConsumedDelta;
                var hours = source?.Conversion?.MinutesPerLeaveDay ?? unit;
                var credit = entry.EntryType == LeaveLedgerEntryType.OvertimeCredit ? entry.AdjustedDelta : 0;
                var used = entry.EntryType == LeaveLedgerEntryType.OvertimeCredit ? 0 : entry.ConsumedDelta - Math.Min(0, entry.AdjustedDelta);
                return new AttendanceCtoTransaction(entry.Id, entry.CreatedAtUtc, source?.RequestId ?? source?.VerificationId ?? entry.OvertimeSourceId,
                    TransactionType(entry.EntryType), Hours(credit, hours), Hours(used, hours), dedicated ? Hours(running, unit) : null,
                    entry.ExpiresOn, entry.EntryType == LeaveLedgerEntryType.OvertimeCredit && entry.ExpiresOn < today ? "Past expiry" : "Recorded");
            }).Reverse().Take(100).ToArray();
            output.Add(new(type.Id, type.Name, period.Id, period.StartDate, period.EndDate, unit, available,
                Hours(total, unit), Hours(total - available, unit), Hours(available, unit),
                dedicated && type.IsActive && type.RequiresBalance && period.EndDate >= today && available > 0, transactions));
        }
        return output.OrderByDescending(row => row.To).ThenBy(row => row.LeaveTypeName).ToArray();
    }

    private static decimal? Hours(decimal days, int? unit) => unit.HasValue ? decimal.Round(days * unit.Value / 60m, 2) : null;

    private static string TransactionType(LeaveLedgerEntryType type) => type switch
    {
        LeaveLedgerEntryType.OvertimeCredit => "Credit",
        LeaveLedgerEntryType.Consumption => "Usage",
        LeaveLedgerEntryType.OvertimeExpiration => "Expiration",
        LeaveLedgerEntryType.OvertimeReversal or LeaveLedgerEntryType.ConsumptionReversal => "Reversal",
        LeaveLedgerEntryType.ReservationRelease => "Reservation release",
        _ => type.ToString()
    };
}
