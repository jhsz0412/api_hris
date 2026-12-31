using Leave.Domain;
using Organization.Application.Interfaces;

namespace Leave.Application;

public sealed class LeaveBalanceService(ILeaveAccess access, ILeaveBalanceRepository repository,
    ILeavePolicyRepository policies, ILeaveOrganizationDirectory organization, ILeaveCalendarProvider calendars,
    ILeaveApplicationRepository applications)
{
    public async Task<LeaveBalanceResponse[]> MyBalancesAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.BalancesRead, write: false);
        var employeeId = actor.EmployeeId is Guid linked && linked != Guid.Empty
            ? linked
            : throw new UnauthorizedAccessException("Your account is not linked to an active employment in the selected company.");
        var accounts = await repository.ListAccountsAsync(actor.CompanyId, employeeId, null, null, ct);
        return await DescribeAccountsAsync(actor.CompanyId, accounts, ct);
    }

    public async Task<LeaveBalanceResponse[]> ListBalancesAsync(Guid? employeeId, Guid? leaveTypeId,
        Guid? leavePeriodId, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.BalancesManage, write: false);
        if (employeeId is Guid selectedEmployee)
            await RequireEmployeeAsync(actor.CompanyId, selectedEmployee, ct);
        var accounts = await repository.ListAccountsAsync(actor.CompanyId, employeeId, leaveTypeId, leavePeriodId, ct);
        return await DescribeAccountsAsync(actor.CompanyId, accounts, ct);
    }

    public async Task<LeaveBalanceOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.BalancesManage, write: false);
        var clock = await calendars.GetClockAsync(actor.CompanyId, ct);
        var employments = await organization.EmploymentsAsync(actor.CompanyId, clock.LocalToday, null, ct);
        var types = await policies.ListTypesAsync(actor.CompanyId, ct);
        var periods = await repository.ListPeriodsAsync(actor.CompanyId, null, ct);
        var typesById = types.ToDictionary(x => x.Id);
        return new(
            employments.Select(x => new LeaveBalanceEmployeeOption(x.EmployeeId, x.EmployeeNumber, x.Name)).ToArray(),
            types.Select(x => new LeaveBalanceTypeOption(x.Id, x.Code, x.Name, x.RequiresBalance, x.IsActive)).ToArray(),
            periods.Select(x => ToPeriodResponse(x, typesById.GetValueOrDefault(x.LeaveTypeId))).ToArray());
    }

    public async Task<LeavePeriodResponse[]> PeriodsAsync(Guid? leaveTypeId, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.BalancesManage, write: false);
        var periods = await repository.ListPeriodsAsync(actor.CompanyId, leaveTypeId, ct);
        var types = (await policies.ListTypesAsync(actor.CompanyId, ct)).ToDictionary(x => x.Id);
        return periods.Select(x => ToPeriodResponse(x, types.GetValueOrDefault(x.LeaveTypeId))).ToArray();
    }

    public async Task<LeavePeriodResponse> SavePeriodAsync(Guid? id, LeavePeriodInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var actor = access.RequireCompany(LeavePermissions.BalancesManage, write: true);
        var leaveTypeId = input.LeaveTypeId ?? throw new ArgumentException("A leave type is required for a leave period.");
        var startDate = input.StartDate ?? throw new ArgumentException("A leave period start date is required.");
        var endDate = input.EndDate ?? throw new ArgumentException("A leave period end date is required.");
        var type = await policies.GetTypeAsync(actor.CompanyId, leaveTypeId, track: false, ct)
            ?? throw new KeyNotFoundException("Leave type not found.");
        var saved = await repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Balances, async () =>
        {
            LeavePeriod? existing = null;
            if (id is Guid periodId)
            {
                existing = await repository.GetPeriodAsync(actor.CompanyId, periodId, track: true, ct)
                    ?? throw new KeyNotFoundException("Leave period not found.");
                LeavePolicyService.CheckVersion(existing.RowVersion, input.RowVersion);
                if (existing.LeaveTypeId != leaveTypeId)
                    throw new ArgumentException("A leave period cannot be moved to another leave type.");
                if ((existing.StartDate != startDate || existing.EndDate != endDate) &&
                    await applications.PeriodHasApplicationsAsync(actor.CompanyId, periodId, ct))
                    throw new InvalidOperationException("Cannot change the dates of a leave period used by an application.");
            }
            else if (input.RowVersion is { Length: > 0 })
            {
                throw new InvalidOperationException("Record changed. Reload and try again.");
            }

            var period = existing ?? new LeavePeriod { CompanyId = actor.CompanyId };
            period.LeaveTypeId = leaveTypeId;
            period.Name = input.Name;
            period.StartDate = startDate;
            period.EndDate = endDate;
            period.Validate();
            if (await repository.PeriodOverlapsAsync(actor.CompanyId, leaveTypeId, period.StartDate, period.EndDate,
                id, ct))
                throw new InvalidOperationException("Leave periods for the same leave type cannot overlap.");
            if (existing is null) repository.AddPeriod(period);
            return period;
        }, ct);
        return ToPeriodResponse(saved, type);
    }

    public Task<bool> DeletePeriodAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.BalancesManage, write: true);
        return repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Balances, async () =>
        {
            var period = await repository.GetPeriodAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Leave period not found.");
            LeavePolicyService.CheckVersion(period.RowVersion, rowVersion);
            if (await repository.PeriodHasAccountsAsync(actor.CompanyId, id, ct))
                throw new InvalidOperationException("Cannot delete a leave period that has balance accounts.");
            if (await applications.PeriodHasApplicationsAsync(actor.CompanyId, id, ct))
                throw new InvalidOperationException("Cannot delete a leave period used by an application.");
            repository.RemovePeriod(period);
            return true;
        }, ct);
    }

    public async Task<LeaveBalanceMutationResponse> GrantAsync(LeaveGrantInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var actor = access.RequireCompany(LeavePermissions.BalancesManage, write: true);
        var employeeId = input.EmployeeId ?? throw new ArgumentException("An employee is required.");
        var leaveTypeId = input.LeaveTypeId ?? throw new ArgumentException("A leave type is required.");
        var leavePeriodId = input.LeavePeriodId ?? throw new ArgumentException("A leave period is required.");
        var days = LeaveBalanceRules.ValidateDays(input.Days, allowNegative: false);
        var reason = LeaveBalanceRules.ValidateReason(input.Reason);
        var key = LeaveBalanceRules.ValidateIdempotencyKey(input.IdempotencyKey);
        var clock = await calendars.GetClockAsync(actor.CompanyId, ct);

        var result = await repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Balances, async () =>
        {
            var existing = await repository.FindEntryByKeyAsync(actor.CompanyId, key, ct);
            if (existing is not null)
            {
                if (existing.EntryType != LeaveLedgerEntryType.OpeningGrant || existing.EmployeeId != employeeId ||
                    existing.LeaveTypeId != leaveTypeId || existing.LeavePeriodId != leavePeriodId ||
                    existing.GrantedDelta != days || existing.AdjustedDelta != 0m || existing.ReservedDelta != 0m ||
                    existing.ConsumedDelta != 0m || existing.Reason != reason)
                    throw new InvalidOperationException("This idempotency key was already used for a different leave balance change.");
                var replayContext = await LoadContextAsync(actor.CompanyId, clock.LocalToday, employeeId, leaveTypeId,
                    leavePeriodId, requireBalance: false, ct);
                var replayAccount = await repository.GetAccountAsync(actor.CompanyId, employeeId, leaveTypeId,
                    leavePeriodId, track: false, ct)
                    ?? throw new InvalidOperationException("The leave balance account for this idempotency key is missing.");
                return new MutationResult(replayAccount, existing, replayContext.Type, replayContext.Period,
                    replayContext.Employee, true);
            }

            var context = await LoadContextAsync(actor.CompanyId, clock.LocalToday, employeeId, leaveTypeId,
                leavePeriodId, requireBalance: true, ct);
            if (await repository.GetAccountAsync(actor.CompanyId, employeeId, leaveTypeId, leavePeriodId,
                track: false, ct) is not null)
                throw new InvalidOperationException("An opening balance has already been recorded for this account. Use an adjustment instead.");
            var account = LeaveAccount.Open(actor.CompanyId, employeeId, leaveTypeId, leavePeriodId, days);
            var entry = LeaveLedgerEntry.OpeningGrant(actor.CompanyId, employeeId, leaveTypeId, leavePeriodId, days,
                reason, key, clock.LocalToday, LeaveCreditBalances.Expiry(context.Type, clock.LocalToday));
            repository.AddAccount(account);
            repository.AddEntry(entry);
            return new MutationResult(account, entry, context.Type, context.Period, context.Employee, false);
        }, ct);
        return ToMutation(result);
    }

    public async Task<LeaveBalanceMutationResponse> AdjustAsync(LeaveAdjustmentInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var actor = access.RequireCompany(LeavePermissions.BalancesManage, write: true);
        var employeeId = input.EmployeeId ?? throw new ArgumentException("An employee is required.");
        var leaveTypeId = input.LeaveTypeId ?? throw new ArgumentException("A leave type is required.");
        var leavePeriodId = input.LeavePeriodId ?? throw new ArgumentException("A leave period is required.");
        var days = LeaveBalanceRules.ValidateDays(input.Days, allowNegative: true);
        var reason = LeaveBalanceRules.ValidateReason(input.Reason);
        var key = LeaveBalanceRules.ValidateIdempotencyKey(input.IdempotencyKey);
        var clock = await calendars.GetClockAsync(actor.CompanyId, ct);

        var result = await repository.WriteAsync(actor.CompanyId, LeaveWriteResources.Balances, async () =>
        {
            var existing = await repository.FindEntryByKeyAsync(actor.CompanyId, key, ct);
            if (existing is not null)
            {
                if (existing.EntryType != LeaveLedgerEntryType.Adjustment || existing.EmployeeId != employeeId ||
                    existing.LeaveTypeId != leaveTypeId || existing.LeavePeriodId != leavePeriodId ||
                    existing.AdjustedDelta != days || existing.GrantedDelta != 0m || existing.ReservedDelta != 0m ||
                    existing.ConsumedDelta != 0m || existing.Reason != reason)
                    throw new InvalidOperationException("This idempotency key was already used for a different leave balance change.");
                var replayContext = await LoadContextAsync(actor.CompanyId, clock.LocalToday, employeeId, leaveTypeId,
                    leavePeriodId, requireBalance: false, ct);
                var replayAccount = await repository.GetAccountAsync(actor.CompanyId, employeeId, leaveTypeId,
                    leavePeriodId, track: false, ct)
                    ?? throw new InvalidOperationException("The leave balance account for this idempotency key is missing.");
                return new MutationResult(replayAccount, existing, replayContext.Type, replayContext.Period,
                    replayContext.Employee, true);
            }

            var context = await LoadContextAsync(actor.CompanyId, clock.LocalToday, employeeId, leaveTypeId,
                leavePeriodId, requireBalance: true, ct);
            var account = await repository.GetAccountAsync(actor.CompanyId, employeeId, leaveTypeId, leavePeriodId,
                track: true, ct)
                ?? throw new KeyNotFoundException("Leave balance account not found. Grant an opening balance first.");
            account.Adjust(days);
            var entry = LeaveLedgerEntry.Adjustment(actor.CompanyId, employeeId, leaveTypeId, leavePeriodId, days,
                reason, key, clock.LocalToday, days > 0 ? LeaveCreditBalances.Expiry(context.Type, clock.LocalToday) : null);
            repository.AddEntry(entry);
            return new MutationResult(account, entry, context.Type, context.Period, context.Employee, false);
        }, ct);
        return ToMutation(result);
    }

    public async Task<LeaveLedgerEntryResponse[]> HistoryAsync(Guid? employeeId, Guid? leaveTypeId,
        Guid? leavePeriodId, int? take, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.BalancesManage, write: false);
        var limit = take ?? 100;
        if (limit is < 1 or > 500) throw new ArgumentException("History take must be between 1 and 500.");
        var entries = await repository.ListEntriesAsync(actor.CompanyId, employeeId, leaveTypeId, leavePeriodId,
            limit, ct);
        return entries.Select(ToEntryResponse).ToArray();
    }

    public async Task<LeaveLedgerEntryResponse[]> MyHistoryAsync(Guid leaveTypeId, Guid leavePeriodId, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.BalancesRead, false);
        var employee = actor.EmployeeId ?? throw new UnauthorizedAccessException("Link your company employment to view credit history.");
        return (await repository.ListEntriesAsync(actor.CompanyId, employee, leaveTypeId, leavePeriodId, 100, ct))
            .Select(ToEntryResponse).ToArray();
    }

    private async Task<LeaveBalanceResponse[]> DescribeAccountsAsync(Guid companyId, LeaveAccount[] accounts,
        CancellationToken ct)
    {
        if (accounts.Length == 0) return [];
        var clock = await calendars.GetClockAsync(companyId, ct);
        var types = (await policies.ListTypesAsync(companyId, ct)).ToDictionary(x => x.Id);
        var periods = (await repository.ListPeriodsAsync(companyId, null, ct)).ToDictionary(x => x.Id);
        var employeeIds = accounts.Select(x => x.EmployeeId).Distinct().ToArray();
        var employees = (await organization.EmploymentsAsync(companyId, clock.LocalToday, employeeIds, ct))
            .ToDictionary(x => x.EmployeeId);
        var entries = (await repository.BalanceEntriesAsync(companyId, employeeIds, null, null, ct))
            .ToLookup(entry => (entry.EmployeeId, entry.LeaveTypeId, entry.LeavePeriodId));
        return accounts
            .Select(account => WithCreditSummary(ToResponse(account,
                employees.GetValueOrDefault(account.EmployeeId),
                types.GetValueOrDefault(account.LeaveTypeId),
                periods.GetValueOrDefault(account.LeavePeriodId)), account,
                entries[(account.EmployeeId, account.LeaveTypeId, account.LeavePeriodId)].ToArray(), clock.LocalToday))
            .OrderBy(x => x.EmployeeName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.LeaveTypeName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.PeriodStartDate)
            .ToArray();
    }

    private async Task<LeaveOrganizationEmployment> RequireEmployeeAsync(Guid companyId, Guid employeeId,
        CancellationToken ct)
    {
        var clock = await calendars.GetClockAsync(companyId, ct);
        var employments = await organization.EmploymentsAsync(companyId, clock.LocalToday, [employeeId], ct);
        return employments.SingleOrDefault(x => x.EmployeeId == employeeId)
            ?? throw new KeyNotFoundException("Employee not found in the selected company.");
    }

    private async Task<LoadedContext> LoadContextAsync(Guid companyId, DateOnly localToday, Guid employeeId,
        Guid leaveTypeId, Guid leavePeriodId, bool requireBalance, CancellationToken ct)
    {
        var type = await policies.GetTypeAsync(companyId, leaveTypeId, track: false, ct)
            ?? throw new KeyNotFoundException("Leave type not found.");
        if (requireBalance && !type.RequiresBalance)
            throw new ArgumentException("This leave type does not require a balance.");
        var period = await repository.GetPeriodAsync(companyId, leavePeriodId, track: false, ct)
            ?? throw new KeyNotFoundException("Leave period not found.");
        if (period.LeaveTypeId != leaveTypeId)
            throw new ArgumentException("The leave period does not belong to the selected leave type.");
        var employments = await organization.EmploymentsAsync(companyId, localToday, [employeeId], ct);
        var employee = employments.SingleOrDefault(x => x.EmployeeId == employeeId)
            ?? throw new KeyNotFoundException("Employee not found in the selected company.");
        return new LoadedContext(type, period, employee);
    }

    private static LeavePeriodResponse ToPeriodResponse(LeavePeriod period, LeaveType? type) =>
        new(period.Id, period.LeaveTypeId, type?.Code ?? string.Empty, type?.Name ?? "Unavailable leave type",
            period.Name, period.StartDate, period.EndDate, period.CreatedAtUtc, period.UpdatedAtUtc, period.RowVersion);

    private static LeaveBalanceResponse ToResponse(LeaveAccount account, LeaveOrganizationEmployment? employee,
        LeaveType? type, LeavePeriod? period) =>
        new(account.EmployeeId, employee?.EmployeeNumber ?? string.Empty, employee?.Name ?? "Unavailable employee",
            account.LeaveTypeId, type?.Code ?? string.Empty, type?.Name ?? "Unavailable leave type",
            account.LeavePeriodId, period?.Name ?? "Unavailable leave period",
            period?.StartDate ?? default, period?.EndDate ?? default,
            account.GrantedDays, account.AdjustedDays, account.ReservedDays, account.ConsumedDays,
            account.AvailableDays, account.CreatedAtUtc, account.UpdatedAtUtc, account.RowVersion);

    private static LeaveLedgerEntryResponse ToEntryResponse(LeaveLedgerEntry entry) =>
        new(entry.Id, entry.EmployeeId, entry.LeaveTypeId, entry.LeavePeriodId, entry.EntryType.ToString(),
            entry.GrantedDelta, entry.AdjustedDelta, entry.ReservedDelta, entry.ConsumedDelta,
            entry.Reason, entry.IdempotencyKey, entry.CreatedAtUtc, entry.OvertimeSourceId, entry.ExpiresOn);

    private static LeaveBalanceResponse WithCreditSummary(LeaveBalanceResponse response, LeaveAccount account,
        LeaveLedgerEntry[] entries, DateOnly today)
    {
        var remaining = LeaveCreditBalances.Remaining(account, entries);
        var next = remaining.Where(item => item.ExpiresOn.HasValue).Min(item => item.ExpiresOn);
        return response with
        {
            AvailableDays = Math.Max(0, account.AvailableDays - remaining.Where(item => item.ExpiresOn < today).Sum(item => item.Days)),
            ExpiredDays = -entries.Where(entry => entry.EntryType is LeaveLedgerEntryType.Expiration or LeaveLedgerEntryType.OvertimeExpiration)
                .Sum(entry => entry.AdjustedDelta),
            NextExpiry = next,
            NextExpiringDays = next.HasValue ? remaining.Where(item => item.ExpiresOn == next).Sum(item => item.Days) : 0,
            CtoAvailableDays = remaining.Where(item => item.IsCto && (item.ExpiresOn is null || item.ExpiresOn >= today)).Sum(item => item.Days)
        };
    }

    private static LeaveBalanceMutationResponse ToMutation(MutationResult result) =>
        new(ToResponse(result.Account, result.Employee, result.Type, result.Period), ToEntryResponse(result.Entry),
            result.Replayed);

    private sealed record LoadedContext(LeaveType Type, LeavePeriod Period, LeaveOrganizationEmployment Employee);

    private sealed record MutationResult(LeaveAccount Account, LeaveLedgerEntry Entry, LeaveType Type,
        LeavePeriod Period, LeaveOrganizationEmployment Employee, bool Replayed);
}
