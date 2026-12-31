using Identity.Application.Interfaces;
using Leave.Application;
using Leave.Domain;
using Offboarding.Application;
using Offboarding.Domain;
using Organization.Application.Interfaces;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;
using Scheduling.Application;
using Timekeeping.Application;

namespace HrisSys.Api.Integrations;

internal sealed class OffboardingReadiness(ICompanyContext company, IOrganizationRepository organization,
    IEmploymentContractRepository contracts, IIdentityRepository identity, ILeaveApplicationRepository leave,
    IEmployeeScheduleCalendar schedule, IAttendanceApplicationStore attendance) : IOffboardingReadiness
{
    public async Task<ClearanceReadiness> CheckAsync(OffboardingCase record, CancellationToken ct)
    {
        if (company.CompanyId != record.CompanyId || company.ReadCompanyIds.Count != 1)
            throw new UnauthorizedAccessException();
        var methods = record.Tasks.Where(x => x.Status != ClearanceTaskStatus.Waived)
            .Select(x => x.Verification).ToHashSet();

        var contractClosed = false;
        if (methods.Contains(TaskVerification.ContractClosed))
        {
            var companyContracts = await contracts.ListAsync(record.CompanyId, ct);
            contractClosed = !companyContracts.Any(x => x.EmployeeId == record.EmployeeId &&
                x.Status is EmploymentContractStatus.PendingApproval or EmploymentContractStatus.Approved or
                    EmploymentContractStatus.Active or EmploymentContractStatus.Signed);
        }

        var accountInactive = false;
        if (methods.Contains(TaskVerification.AccountReview))
            accountInactive = !await identity.HasActiveEmployeeAccountAsync(record.CompanyId, record.EmployeeId, ct);

        var documentTypes = new HashSet<Guid>();
        if (methods.Contains(TaskVerification.DocumentRequirement))
        {
            var completeness = await organization.EmployeeCompletenessReadAsync(record.EmployeeId, EmployeeReadScope.Global,
                EmployeeReadScope.None, EmployeeReadScope.Global, EmployeeReadScope.None, ct);
            if (completeness is not null)
                documentTypes = (completeness.DocumentRequirements ?? [])
                    .Where(x => x.Status is "Compliant" or "Expiring" or "Exempt")
                    .Select(x => x.DocumentTypeId).ToHashSet();
        }

        var leaveReviewed = false;
        if (methods.Contains(TaskVerification.LeaveReview))
        {
            var pending = await CompanyLeaveAsync(record.CompanyId, record.EmployeeId,
                LeaveApplicationStatus.SubmissionPending, null, ct);
            var awaiting = await CompanyLeaveAsync(record.CompanyId, record.EmployeeId,
                LeaveApplicationStatus.Pending, null, ct);
            var approvedAfter = await CompanyLeaveAsync(record.CompanyId, record.EmployeeId,
                LeaveApplicationStatus.Approved, record.LastWorkingDay.AddDays(1), ct);
            leaveReviewed = pending.Length == 0 && awaiting.Length == 0 &&
                !approvedAfter.Any(x => x.StartDate > record.LastWorkingDay);
        }

        var scheduleReviewed = false;
        if (methods.Contains(TaskVerification.SchedulingReview))
        {
            var from = record.EffectiveDate;
            var end = from.AddYears(1);
            var anyPublished = false;
            while (from <= end)
            {
                var to = from.AddDays(92);
                if (to > end) to = end;
                try
                {
                    if ((await schedule.ReadPublishedAsync(record.CompanyId, record.EmployeeId, from, to, ct))
                        .Any(x => x.IsPublished))
                    {
                        anyPublished = true;
                        break;
                    }
                }
                catch (KeyNotFoundException)
                {
                    // No employment schedule exists for this range.
                }
                from = to.AddDays(1);
            }
            scheduleReviewed = !anyPublished && await attendance.OutstandingAsync(record.CompanyId, record.EmployeeId, ct) == 0;
        }

        return new(contractClosed, accountInactive, leaveReviewed, scheduleReviewed, documentTypes);
    }

    private async Task<LeaveApplication[]> CompanyLeaveAsync(Guid companyId, Guid employeeId,
        LeaveApplicationStatus status, DateOnly? from, CancellationToken ct)
    {
        var rows = new List<LeaveApplication>();
        for (var offset = 0; ; offset += 100)
        {
            var page = await leave.ListCompanyAsync(companyId,
                new LeaveAdminFilter(employeeId, null, status, from, null, offset), ct);
            rows.AddRange(page);
            if (page.Length < 100) return rows.ToArray();
        }
    }
}
