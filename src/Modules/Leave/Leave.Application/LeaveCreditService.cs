using Leave.Domain;
using Organization.Application.Interfaces;

namespace Leave.Application;

public enum LeaveCreditOperation { Allocate = 1, Accrue = 2, CarryOver = 3, Expire = 4 }
public sealed record LeaveCreditInput(LeaveCreditOperation Operation, Guid PeriodId, Guid[]? EmployeeIds,
    DateOnly EffectiveDate, decimal? Days = null, string? Reason = null, Guid? OperationId = null);
public sealed record LeaveCreditResult(Guid EmployeeId, string EmployeeName, decimal Days, string Status);

public sealed class LeaveCreditService(ILeaveAccess access, ILeaveBalanceRepository balances,
    ILeavePolicyRepository policies, ILeaveOrganizationDirectory organization, ILeaveCalendarProvider calendars)
{
    public async Task<LeaveCreditResult[]> RunAsync(LeaveCreditInput input, bool execute, CancellationToken ct)
    {
        var company = access.RequireCompany(LeavePermissions.BalancesManage, execute).CompanyId;
        var today = (await calendars.GetClockAsync(company, ct)).LocalToday;
        if (!Enum.IsDefined(input.Operation) || input.EffectiveDate == default || input.EffectiveDate > today)
            throw new ArgumentException("Select a credit operation and an effective date on or before today.");
        if (input.EmployeeIds is { Length: > 500 })
            throw new ArgumentException("Select up to 500 employees or leave the selection blank for a policy run.");
        return execute
            ? await balances.WriteAsync(company, LeaveWriteResources.Balances, () => EvaluateAsync(company, input, true, ct), ct)
            : await EvaluateAsync(company, input, false, ct);
    }

    private async Task<LeaveCreditResult[]> EvaluateAsync(Guid company, LeaveCreditInput input, bool execute, CancellationToken ct)
    {
        var period = await balances.GetPeriodAsync(company, input.PeriodId, false, ct)
            ?? throw new KeyNotFoundException("Leave period not found.");
        var policy = await policies.GetTypeAsync(company, period.LeaveTypeId, false, ct)
            ?? throw new KeyNotFoundException("Leave type not found.");
        if (input.Operation != LeaveCreditOperation.Expire && (!policy.IsActive || !policy.RequiresBalance ||
            input.EffectiveDate < period.StartDate || input.EffectiveDate > period.EndDate))
            throw new ArgumentException("Choose an active balance policy and a credit date inside the selected period.");

        var selected = input.EmployeeIds?.Distinct().ToArray() ?? [];
        var accounts = await balances.ListAccountsAsync(company, null, policy.Id, period.Id, ct);
        var targetIds = input.Operation == LeaveCreditOperation.Expire && selected.Length == 0
            ? accounts.Select(account => account.EmployeeId).ToArray() : selected;
        var roster = await organization.EmploymentsAsync(company, input.EffectiveDate, targetIds.Length == 0 ? null : targetIds, ct);
        if (selected.Any(id => roster.All(employee => employee.EmployeeId != id)))
            throw new KeyNotFoundException("One or more employments do not belong to the selected company.");
        if (input.Operation == LeaveCreditOperation.Allocate && selected.Length == 0)
            throw new ArgumentException("Select the employees who should receive this allocation.");

        LeavePeriod? previousPeriod = null;
        if (input.Operation == LeaveCreditOperation.CarryOver)
        {
            if (policy.MaximumCarryoverDays is null) throw new ArgumentException("Carryover is disabled for this policy.");
            previousPeriod = (await balances.ListPeriodsAsync(company, policy.Id, ct))
                .Where(item => item.EndDate < period.StartDate).MaxBy(item => item.EndDate)
                ?? throw new ArgumentException("Configure a preceding leave period before running carryover.");
        }

        var amount = input.Operation switch
        {
            LeaveCreditOperation.Allocate => LeaveBalanceRules.ValidateDays(input.Days ?? 0, false),
            LeaveCreditOperation.Accrue => AccrualAmount(policy, input.EffectiveDate),
            _ => 0
        };
        var reason = input.Operation == LeaveCreditOperation.Allocate
            ? LeaveBalanceRules.ValidateReason(input.Reason)
            : input.Operation == LeaveCreditOperation.Accrue ? "Scheduled leave accrual" : "Leave carryover";
        if (input.Operation == LeaveCreditOperation.Allocate && (input.OperationId is null || input.OperationId == Guid.Empty))
            throw new ArgumentException("An allocation operation ID is required.");

        var entries = (await balances.BalanceEntriesAsync(company, roster.Select(item => item.EmployeeId).ToArray(),
            policy.Id, null, ct)).ToLookup(entry => (entry.EmployeeId, entry.LeavePeriodId));
        var results = new List<LeaveCreditResult>(roster.Length);
        foreach (var employee in roster)
        {
            var employeeId = employee.EmployeeId;
            var account = accounts.FirstOrDefault(item => item.EmployeeId == employeeId);
            var ledger = entries[(employeeId, period.Id)].ToArray();
            var result = await EvaluateEmployeeAsync(employee);
            results.Add(new(employeeId, employee.Name, result.Days, result.Status));

            async Task<(decimal Days, string Status)> EvaluateEmployeeAsync(LeaveOrganizationEmployment employment)
            {
                if (input.Operation == LeaveCreditOperation.Expire)
                {
                    if (account is null) return (0, "No balance");
                    var expired = LeaveCreditBalances.Expiring(account, ledger).Where(item => item.ExpiresOn < input.EffectiveDate).ToArray();
                    var total = expired.Sum(item => item.Days);
                    if (total == 0) return (0, "Nothing due");
                    if (account.ReservedDays > 0) return (total, "Resolve reservations first");
                    if (execute)
                    {
                        var tracked = await AccountAsync(company, employeeId, period, ct);
                        foreach (var credit in expired)
                        {
                            var sequence = ledger.Count(item => item.RelatedCreditId == credit.CreditId);
                            balances.AddEntry(LeaveLedgerEntry.ApplyCreditChange(tracked, LeaveLedgerEntryType.Expiration,
                                -credit.Days, input.EffectiveDate, null, "Unused credit expired",
                                $"expiry:{credit.CreditId:N}:{sequence}", credit.CreditId));
                        }
                    }
                    return (total, execute ? "Expired" : "Ready");
                }

                var effective = input.EffectiveDate;
                var year = effective.Year;
                var creditKind = input.Operation == LeaveCreditOperation.Allocate ? LeaveLedgerEntryType.Allocation :
                    input.Operation == LeaveCreditOperation.Accrue ? LeaveLedgerEntryType.Accrual : LeaveLedgerEntryType.CarryoverIn;
                var key = input.Operation switch
                {
                    LeaveCreditOperation.Allocate => $"bulk:{input.OperationId:N}:{employeeId:N}",
                    LeaveCreditOperation.Accrue when policy.CreditMethod == LeaveCreditMethod.Monthly => $"leave:{policy.Id:N}:{employeeId:N}:{effective:yyyyMM}",
                    LeaveCreditOperation.Accrue => $"leave:{policy.Id:N}:{employeeId:N}:{year}",
                    _ => $"carry:{previousPeriod!.Id:N}:{employeeId:N}:in"
                };
                var prior = await balances.FindEntryByKeyAsync(company, key, ct);
                if (prior is not null)
                {
                    if (prior.EntryType != creditKind || prior.EmployeeId != employeeId || prior.LeaveTypeId != policy.Id ||
                        (input.Operation == LeaveCreditOperation.Allocate &&
                         (prior.LeavePeriodId != period.Id || prior.AdjustedDelta != amount || prior.EffectiveDate != effective || prior.Reason != reason)))
                        throw new InvalidOperationException("This operation key already belongs to a different credit.");
                    return (prior.AdjustedDelta, "Already recorded");
                }
                if (!employment.IsEligible || !policy.IsEligibleFor(employment.EmploymentTypeId, employment.JobClassification,
                        employment.EmploymentStartDate, effective))
                    return (0, "Ineligible");

                var days = amount;
                LeaveAccount? previous = null;
                if (previousPeriod is not null)
                {
                    previous = await balances.GetAccountAsync(company, employeeId, policy.Id, previousPeriod.Id, execute, ct);
                    if (previous is null || previous.AvailableDays <= 0) return (0, "No preceding balance");
                    var preceding = entries[(employeeId, previousPeriod.Id)].ToArray();
                    if (previous.ReservedDays > 0) return (0, "Resolve reservations first");
                    if (preceding.Where(entry => entry.OvertimeSourceId.HasValue).Sum(entry => entry.AdjustedDelta) > 0)
                        return (0, "Reconcile CTO separately");
                    if (LeaveCreditBalances.Expiring(previous, preceding).Any(item => item.ExpiresOn < effective))
                        return (0, "Process expired credits first");
                    days = Math.Min(previous.AvailableDays, policy.MaximumCarryoverDays!.Value);
                }
                if (input.Operation == LeaveCreditOperation.Accrue &&
                    entries.Where(group => group.Key.EmployeeId == employeeId).SelectMany(group => group)
                        .Any(entry => entry.EntryType == LeaveLedgerEntryType.Accrual && entry.EffectiveDate?.Year == year &&
                            entry.IdempotencyKey is string previousKey && previousKey.EndsWith($":{year}", StringComparison.Ordinal) ==
                            (policy.CreditMethod == LeaveCreditMethod.Monthly)))
                    return (0, "Credit method changed this year");
                if (days <= 0) return (0, "Nothing due");
                if (execute)
                {
                    var target = await AccountAsync(company, employeeId, period, ct);
                    var credit = LeaveLedgerEntry.ApplyCreditChange(target, creditKind, days, effective,
                        LeaveCreditBalances.Expiry(policy, effective), reason, key);
                    if (previous is not null)
                        balances.AddEntry(LeaveLedgerEntry.ApplyCreditChange(previous, LeaveLedgerEntryType.CarryoverOut,
                            -days, effective, null, reason, $"carry:{previous.LeavePeriodId:N}:{employeeId:N}:out", credit.Id));
                    balances.AddEntry(credit);
                }
                return (days, execute ? "Recorded" : "Ready");
            }
        }
        return [.. results];
    }

    private static decimal AccrualAmount(LeaveType policy, DateOnly effective)
    {
        if (policy.CreditMethod == LeaveCreditMethod.Manual || policy.AnnualEntitlementDays is not decimal annual)
            throw new ArgumentException("This leave policy does not generate scheduled credits.");
        if (policy.CreditMethod == LeaveCreditMethod.Annual) return annual;
        return decimal.Round(annual * effective.Month / 12, 2) - decimal.Round(annual * (effective.Month - 1) / 12, 2);
    }

    private async Task<LeaveAccount> AccountAsync(Guid company, Guid employeeId, LeavePeriod period, CancellationToken ct)
    {
        var account = await balances.GetAccountAsync(company, employeeId, period.LeaveTypeId, period.Id, true, ct);
        if (account is not null) return account;
        account = new LeaveAccount { CompanyId = company, EmployeeId = employeeId, LeaveTypeId = period.LeaveTypeId, LeavePeriodId = period.Id };
        balances.AddAccount(account);
        return account;
    }
}
