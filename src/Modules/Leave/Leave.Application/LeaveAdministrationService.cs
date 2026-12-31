using Leave.Domain;
using Organization.Application.Interfaces;

namespace Leave.Application;

public sealed class LeaveAdministrationService(ILeaveAccess access, ILeaveApplicationRepository applications,
    ILeavePolicyRepository policies, ILeaveBalanceRepository balances, ILeaveSubmissionStore submissions,
    LeaveApplicationService drafts, LeaveSubmissionService workflow, ILeaveOrganizationDirectory organization,
    ILeaveCalendarProvider calendar, TimeProvider clock, IApprovalOrganizationDirectory departments)
{
    public async Task<LeaveAdminOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.AdministrationRead, write: false);
        var today = (await calendar.GetClockAsync(actor.CompanyId, ct)).LocalToday;
        var employees = await organization.EmploymentsAsync(actor.CompanyId, today, null, ct);
        var types = await policies.ListTypesAsync(actor.CompanyId, ct);
        return new(employees.Select(employee => new LeaveBalanceEmployeeOption(employee.EmployeeId, employee.EmployeeNumber, employee.Name)).ToArray(),
            types.Select(type => new LeaveApplicationTypeOption(type.Id, type.Name, type.RequiresBalance, type.RequiresAttachment)).ToArray(),
            await departments.DepartmentsAsync(actor.CompanyId, null, ct), today);
    }

    public async Task<LeaveOverview> OverviewAsync(Guid? departmentId, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.AdministrationRead, false);
        var today = (await calendar.GetClockAsync(actor.CompanyId, ct)).LocalToday;
        var employees = await DepartmentEmploymentsAsync(actor.CompanyId, departmentId, today, ct);
        var counts = await applications.CountsAsync(actor.CompanyId, employees, today, ct);
        if (!actor.CanManageBalances) return new(counts, null);

        var currentPeriods = (await balances.ListPeriodsAsync(actor.CompanyId, null, ct))
            .Where(period => period.StartDate <= today && today <= period.EndDate).Select(period => period.Id).ToHashSet();
        var employeeIds = employees?.ToHashSet();
        var accounts = (await balances.ListAccountsAsync(actor.CompanyId, null, null, null, ct))
            .Where(account => currentPeriods.Contains(account.LeavePeriodId) &&
                (employeeIds is null || employeeIds.Contains(account.EmployeeId))).ToArray();
        var entries = (await balances.BalanceEntriesAsync(actor.CompanyId,
            accounts.Select(account => account.EmployeeId).Distinct().ToArray(), null, null, ct))
            .ToLookup(entry => (entry.EmployeeId, entry.LeaveTypeId, entry.LeavePeriodId));
        var through = today.AddDays(30);
        decimal available = 0, expiring = 0, used = 0, reserved = 0;
        foreach (var account in accounts)
        {
            var remaining = LeaveCreditBalances.Remaining(account,
                entries[(account.EmployeeId, account.LeaveTypeId, account.LeavePeriodId)].ToArray());
            available += account.AvailableDays - remaining.Where(credit => credit.ExpiresOn < today).Sum(credit => credit.Days);
            expiring += remaining.Where(credit => credit.ExpiresOn >= today && credit.ExpiresOn <= through).Sum(credit => credit.Days);
            used += account.ConsumedDays;
            reserved += account.ReservedDays;
        }
        var denominator = available + used + reserved;
        return new(counts, new(available, used, denominator > 0 ? decimal.Round(100 * used / denominator, 1) : 0, expiring, through));
    }

    public async Task<LeaveCalendarRow[]> CalendarAsync(Guid? departmentId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.AdministrationRead, false);
        if (from == default || to < from || to.DayNumber - from.DayNumber >= 93)
            throw new ArgumentException("Select a calendar range of 1 to 93 days.");
        var today = (await calendar.GetClockAsync(actor.CompanyId, ct)).LocalToday;
        var employees = await DepartmentEmploymentsAsync(actor.CompanyId, departmentId, today, ct);
        var rows = await applications.ApprovedDaysAsync(actor.CompanyId, employees, from, to, ct);
        if (rows.Length == 0) return [];
        var names = (await organization.EmploymentsAsync(actor.CompanyId, today, rows.Select(row => row.EmployeeId).Distinct().ToArray(), ct))
            .ToDictionary(employee => employee.EmployeeId, employee => employee.Name);
        return rows.GroupBy(row => (row.EmployeeId, row.WorkDate)).Select(group => new LeaveCalendarRow(
            group.Key.EmployeeId, names.GetValueOrDefault(group.Key.EmployeeId, "Unavailable employment"),
            group.Key.WorkDate, group.Sum(row => row.Days))).OrderBy(row => row.WorkDate).ThenBy(row => row.EmployeeName).ToArray();
    }

    private async Task<Guid[]?> DepartmentEmploymentsAsync(Guid company, Guid? departmentId, DateOnly today, CancellationToken ct)
    {
        if (departmentId is not Guid department) return null;
        if ((await departments.DepartmentsAsync(company, [department], ct)).Length != 1)
            throw new KeyNotFoundException("Department not found in the selected company.");
        return (await organization.EmploymentsAsync(company, today, null, ct)).Where(employee => employee.DepartmentId == department)
            .Select(employee => employee.EmployeeId).ToArray();
    }

    public async Task<LeaveAdminRow[]> ListAsync(LeaveAdminFilter filter, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.AdministrationRead, write: false);
        if (filter.Offset < 0 || filter.From > filter.To || filter.Status is LeaveApplicationStatus status && !Enum.IsDefined(status))
            throw new ArgumentException("The leave filters are invalid.");
        var rows = await applications.ListCompanyAsync(actor.CompanyId, filter, ct);
        if (rows.Length == 0) return [];
        var today = (await calendar.GetClockAsync(actor.CompanyId, ct)).LocalToday;
        var employees = (await organization.EmploymentsAsync(actor.CompanyId, today, rows.Select(row => row.EmployeeId).Distinct().ToArray(), ct))
            .ToDictionary(employee => employee.EmployeeId);
        var types = (await policies.ListTypesAsync(actor.CompanyId, ct)).ToDictionary(type => type.Id, type => type.Name);
        return rows.Select(app => Row(app, types.GetValueOrDefault(app.LeaveTypeId), employees.GetValueOrDefault(app.EmployeeId))).ToArray();
    }

    public async Task<LeaveAdminDetails> DetailsAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.AdministrationRead, write: false);
        var item = await RequireApplicationAsync(actor.CompanyId, id, track: false, ct);
        return await DescribeAsync(actor, item, ct);
    }

    public async Task<LeaveAttachmentFile> DownloadAsync(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.AdministrationRead, write: false);
        if (!actor.CanViewSensitiveLeave) throw new UnauthorizedAccessException();
        await RequireApplicationAsync(actor.CompanyId, id, track: false, ct);
        return await drafts.LoadAttachmentAsync(actor.CompanyId, id, attachmentId, ct);
    }

    public async Task CancelApprovedAsync(Guid id, ApprovedLeaveCancellationInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.AdministrationCancel, write: true);
        var reason = LeaveBalanceRules.ValidateReason(input.Reason);
        await applications.WriteAsync(actor.CompanyId, async () =>
        {
            var app = await RequireApplicationAsync(actor.CompanyId, id, track: true, ct);
            if (app.Status == LeaveApplicationStatus.Cancelled)
            {
                var history = await applications.HistoryAsync(actor.CompanyId, id, ct);
                if (history.LastOrDefault() is { Kind: LeaveApplicationEventKind.ApprovedLeaveCancelled, Reason: var recorded }
                    && recorded == reason) return true;
            }
            LeavePolicyService.CheckVersion(app.RowVersion, input.RowVersion);
            if (app.Status != LeaveApplicationStatus.Approved || app.SubmissionKey is not Guid key)
                throw new InvalidOperationException("Only approved leave can be cancelled by HR.");
            var today = (await calendar.GetClockAsync(actor.CompanyId, ct)).LocalToday;
            if (today >= app.Days.Min(day => day.Date))
                throw new InvalidOperationException("Approved leave can only be cancelled before its first leave day.");
            var intent = await submissions.FindAsync(actor.CompanyId, key, track: false, ct);
            if (intent is not { RequestId: not null, FinishedAtUtc: not null } || intent.ApplicationId != id)
                throw new InvalidOperationException("The completed approval cycle is missing.");
            if (intent.ReservedDays > 0m)
            {
                var balance = await balances.GetAccountAsync(actor.CompanyId, app.EmployeeId, app.LeaveTypeId,
                    app.LeavePeriodId, track: true, ct) ?? throw new InvalidOperationException("The original leave balance is missing.");
                balances.AddEntry(balance.ReverseConsumption(id, key, intent.ReservedDays));
            }
            app.CancelApproved();
            applications.Record(app, LeaveApplicationEventKind.ApprovedLeaveCancelled, clock.GetUtcNow().UtcDateTime, actor.UserId, reason);
            return true;
        }, ct);
    }

    private async Task<LeaveAdminDetails> DescribeAsync(LeaveActor actor, LeaveApplication app, CancellationToken ct)
    {
        var today = (await calendar.GetClockAsync(actor.CompanyId, ct)).LocalToday;
        var employee = (await organization.EmploymentsAsync(actor.CompanyId, today, [app.EmployeeId], ct)).SingleOrDefault();
        var type = await policies.GetTypeAsync(actor.CompanyId, app.LeaveTypeId, track: false, ct);
        var history = await applications.HistoryAsync(actor.CompanyId, app.Id, ct);
        var progress = await workflow.ProgressAsync(app, ct, administration: true);
        var canCancel = actor.CanCancelApprovedLeave && app.Status == LeaveApplicationStatus.Approved && today < app.Days.Min(day => day.Date);
        var days = app.Days.OrderBy(day => day.Date).Select(day => day.Describe()).ToArray();
        var privateDetails = actor.CanViewSensitiveLeave ? await drafts.DescribeAsync(app, ct) : null;
        return new(Row(app, type?.Name, employee), LeaveHistory.Describe(history, actor.CanViewSensitiveLeave), progress, privateDetails,
            canCancel, app.RowVersion, days);
    }

    private async Task<LeaveApplication> RequireApplicationAsync(Guid companyId, Guid id, bool track, CancellationToken ct) =>
        await applications.FindAsync(companyId, id, track, ct) ?? throw new KeyNotFoundException("Leave application not found.");

    private static LeaveAdminRow Row(LeaveApplication app, string? type, LeaveOrganizationEmployment? employee) =>
        new(LeaveApplicationService.Summary(app, type ?? "Unavailable leave type"), employee?.Name ?? "Unavailable employment", employee?.EmployeeNumber ?? "");
}
