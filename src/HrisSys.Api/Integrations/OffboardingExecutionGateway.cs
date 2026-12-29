using HrisSys.Api.Authorization;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Leave.Application;
using Leave.Domain;
using Offboarding.Application;
using Offboarding.Domain;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;
using Scheduling.Application;

namespace HrisSys.Api.Integrations;

internal sealed class OffboardingExecutionGateway(
    CurrentAccess current,
    IEmploymentContractRepository contractRepository,
    EmploymentContractService contracts,
    ILeaveApplicationRepository leaveRepository,
    LeaveAdministrationService leaveAdministration,
    IEmployeeScheduleCalendar scheduleCalendar,
    ICompanyEmploymentService companyEmployments,
    IIdentityRepository identity,
    ISeparationDirectory directory) : IOffboardingExecutionGateway
{
    private static readonly string[] RequiredGrants =
    [
        "employees.manage",
        "employees.private",
        PersonnelManagementPermissions.ContractsManage,
        PersonnelManagementPermissions.ContractsRead,
        LeavePermissions.AdministrationCancel,
        LeavePermissions.AdministrationRead
    ];

    public async Task<OffboardingObligationDraft[]> ReconcileContractsAsync(OffboardingCase item,
        string executionReference, CancellationToken ct)
    {
        using var scope = EnterCompanyScope(item.CompanyId);
        var rows = (await contractRepository.ListAsync(item.CompanyId, ct))
            .Where(x => x.EmployeeId == item.EmployeeId)
            .OrderBy(x => x.ContractNumber).ThenBy(x => x.Id)
            .ToArray();
        var obligations = new List<OffboardingObligationDraft>();
        var reason = $"Employment separation effective {item.EffectiveDate:yyyy-MM-dd} ({executionReference})";
        foreach (var contract in rows)
        {
            if (contract.Status == EmploymentContractStatus.Active)
            {
                if (contract.StartDate <= item.EffectiveDate)
                {
                    await contracts.TerminateAsync(contract.Id,
                        new ContractTerminationInput(item.EffectiveDate, reason, contract.RowVersion), ct);
                    continue;
                }
                obligations.Add(new(OffboardingObligationKind.Contract, contract.Id.ToString("D"),
                    $"Contract {contract.ContractNumber} is Active from {contract.StartDate:yyyy-MM-dd}, after the " +
                    $"separation effective date {item.EffectiveDate:yyyy-MM-dd}; resolve it in Personnel."));
                continue;
            }
            if (contract.Status is EmploymentContractStatus.PendingApproval or EmploymentContractStatus.Approved
                or EmploymentContractStatus.Signed)
                obligations.Add(new(OffboardingObligationKind.Contract, contract.Id.ToString("D"),
                    $"Contract {contract.ContractNumber} is {contract.Status} at separation; review and resolve it in Personnel."));
        }
        return obligations.ToArray();
    }

    public async Task<OffboardingObligationDraft[]> ReconcileLeaveAsync(OffboardingCase item,
        string executionReference, CancellationToken ct)
    {
        using var scope = EnterCompanyScope(item.CompanyId);
        var today = await directory.TodayAsync(item.CompanyId, ct);
        var rows = await CompanyLeaveAsync(item.CompanyId, item.EmployeeId, item.LastWorkingDay.AddDays(1), ct);
        var obligations = new List<OffboardingObligationDraft>();
        var reason = $"Employment separation effective {item.EffectiveDate:yyyy-MM-dd} ({executionReference})";
        foreach (var row in rows.OrderBy(x => x.StartDate).ThenBy(x => x.Id))
        {
            if (row.Status == LeaveApplicationStatus.Approved)
            {
                if (today < row.StartDate)
                {
                    await leaveAdministration.CancelApprovedAsync(row.Id,
                        new ApprovedLeaveCancellationInput(row.RowVersion, reason), ct);
                    continue;
                }
                obligations.Add(new(OffboardingObligationKind.Leave, row.Id.ToString("D"),
                    $"Approved leave from {row.StartDate:yyyy-MM-dd} to {row.EndDate:yyyy-MM-dd} has already started " +
                    "and extends past the last working day; review it in Leave."));
                continue;
            }
            if (row.Status is LeaveApplicationStatus.Pending or LeaveApplicationStatus.SubmissionPending)
                obligations.Add(new(OffboardingObligationKind.Leave, row.Id.ToString("D"),
                    $"Leave application ({row.Status}) from {row.StartDate:yyyy-MM-dd} to {row.EndDate:yyyy-MM-dd} " +
                    "extends past the last working day; resolve it in Leave."));
        }
        return obligations.ToArray();
    }

    public async Task<OffboardingObligationDraft[]> ReconcileSchedulingAsync(OffboardingCase item,
        string executionReference, CancellationToken ct)
    {
        using var scope = EnterCompanyScope(item.CompanyId);
        _ = executionReference;
        var from = item.EffectiveDate;
        var end = from.AddYears(1);
        var published = new List<DateOnly>();
        while (from <= end)
        {
            var to = from.AddDays(92);
            if (to > end) to = end;
            try
            {
                published.AddRange((await scheduleCalendar.ReadPublishedAsync(item.CompanyId, item.EmployeeId, from, to, ct))
                    .Where(x => x.IsPublished).Select(x => x.WorkDate));
            }
            catch (KeyNotFoundException)
            {
                // No employment schedule exists for this range.
            }
            from = to.AddDays(1);
        }
        if (published.Count == 0) return [];
        var first = published.Min();
        var last = published.Max();
        return
        [
            new(OffboardingObligationKind.Scheduling, $"schedule:{item.EffectiveDate:yyyyMMdd}",
                $"Published schedule remains for {published.Count} day(s) from {first:yyyy-MM-dd} to {last:yyyy-MM-dd} " +
                "after the separation effective date; review and update it in Scheduling.")
        ];
    }

    public async Task SeparateAsync(OffboardingCase item, string executionReference, CancellationToken ct)
    {
        using var scope = EnterCompanyScope(item.CompanyId);
        await companyEmployments.SeparateAsync(item.EmployeeId, new CompanySeparationRequest
        {
            EffectiveDate = item.EffectiveDate,
            SeparationReasonId = item.ReasonId,
            Reason = $"Offboarding clearance execution {executionReference}",
            ExecutionReference = executionReference
        }, ct);
    }

    public async Task RevokeAccessAsync(OffboardingCase item, string executionReference, CancellationToken ct)
    {
        using var scope = EnterCompanyScope(item.CompanyId);
        _ = executionReference;
        await identity.DeactivateCompanyMembershipsAsync(item.CompanyId, item.EmployeeId, ct);
    }

    private async Task<LeaveApplication[]> CompanyLeaveAsync(Guid companyId, Guid employeeId, DateOnly from,
        CancellationToken ct)
    {
        var rows = new List<LeaveApplication>();
        for (var offset = 0; ; offset += 100)
        {
            var page = await leaveRepository.ListCompanyAsync(companyId,
                new LeaveAdminFilter(employeeId, null, null, from, null, offset), ct);
            rows.AddRange(page);
            if (page.Length < 100) return rows.ToArray();
        }
    }

    private IDisposable EnterCompanyScope(Guid companyId)
    {
        if (companyId == Guid.Empty) throw new ArgumentException("A company is required for execution.");
        var previous = new ScopeState(current.CompanyId, current.SelectedCompanyIds, current.GroupRead,
            current.GroupWrite, current.Grants, current.EmployeeId, current.DepartmentId);
        current.CompanyId = companyId;
        current.SelectedCompanyIds = [companyId];
        current.GroupRead = true;
        current.GroupWrite = true;
        var grants = current.Grants.ToList();
        foreach (var permission in RequiredGrants)
        {
            if (!grants.Any(g => g.CompanyId == companyId && g.Permission == permission &&
                    g.ScopeType == ScopeType.Organization))
                grants.Add(new Grant(permission, ScopeType.Organization, null) { CompanyId = companyId });
        }
        current.Grants = grants;
        return new ScopeReset(current, previous);
    }

    private sealed record ScopeState(Guid? CompanyId, Guid[] SelectedCompanyIds, bool GroupRead, bool GroupWrite,
        IReadOnlyList<Grant> Grants, Guid? EmployeeId, Guid? DepartmentId);

    private sealed class ScopeReset(CurrentAccess current, ScopeState previous) : IDisposable
    {
        public void Dispose()
        {
            current.CompanyId = previous.CompanyId;
            current.SelectedCompanyIds = previous.SelectedCompanyIds;
            current.GroupRead = previous.GroupRead;
            current.GroupWrite = previous.GroupWrite;
            current.Grants = previous.Grants;
            current.EmployeeId = previous.EmployeeId;
            current.DepartmentId = previous.DepartmentId;
        }
    }
}
