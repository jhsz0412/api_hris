using System.Globalization;
using Benefits.Domain;

namespace Benefits.Application;

public interface IBenefitOverviewStore
{
    Task<BenefitUtilizationRow[]> UtilizationAsync(Guid company, DateOnly from, DateOnly to, CancellationToken ct);
}

public sealed record BenefitUtilizationRow(Guid EnrollmentId, BenefitEntitlementUnit Unit, DateOnly Date, decimal Amount);
public sealed record BenefitUtilizationSummary(string Category, string Department, string Month, string Unit, decimal Amount);
public sealed record BenefitPremiumSummary(string Currency, decimal EmployerCommitment, decimal EmployeeCommitment);
public sealed record BenefitSettlementSummary(string Currency, decimal ConfirmedAmount);
public sealed record BenefitOverviewView(DateOnly AsOf, DateOnly From, DateOnly To, int ActivePlans,
    int ActiveEnrollments, int EligibleAwaitingEnrollment, int PendingRequests, int ApprovedUnsettled, int ExpiringCoverage,
    BenefitChoice[] Departments, BenefitPremiumSummary[] ConfiguredPremiums, BenefitUtilizationSummary[] Utilization,
    BenefitSettlementSummary[] ConfirmedSettlements);

public sealed class BenefitOverviewService(IBenefitsAccess access, IBenefitsDirectory directory, IBenefitCatalog catalog,
    IBenefitEnrollmentStore enrollments, IBenefitRequestStore requests, IBenefitOverviewStore ledger, BenefitCoverageReviewService review)
{
    public async Task<BenefitOverviewView> GetAsync(DateOnly? from, DateOnly? to, Guid? department, CancellationToken ct)
    {
        var company = access.Require(BenefitsPermissions.OverviewRead, false).CompanyId;
        var today = await directory.TodayAsync(company, ct);
        var through = to ?? today;
        var start = from ?? DateOnly.FromDayNumber(Math.Max(0, through.DayNumber - 89));
        if (start == default || through == default || start > through || through.DayNumber - start.DayNumber > 366)
            throw new ArgumentException("Select a reporting period of up to 367 days.");
        var people = (await directory.EmploymentsAsync(company, ct)).ToDictionary(x => x.EmployeeId);
        var departmentOptions = (await directory.OptionsAsync(company, ct)).Departments;
        if (department.HasValue && !departmentOptions.Any(x => x.Id == department.Value))
            throw new KeyNotFoundException("The department is unavailable in this company.");
        bool Includes(Guid employee) => !department.HasValue || people.GetValueOrDefault(employee)?.DepartmentId == department;
        var planRows = await catalog.PlansAsync(company, ct);
        var activePlans = planRows.Where(row => row.Status == BenefitPlanStatus.Published)
            .Count(row => row.Definition().EffectiveFrom <= today &&
                (row.Definition().EffectiveTo is null || row.Definition().EffectiveTo >= today));
        var coverage = (await enrollments.EnrollmentsAsync(company, null, null, ct)).Where(row => Includes(row.EmployeeId))
            .ToDictionary(row => row.Id);
        var active = coverage.Values.Where(row => row.Status == BenefitEnrollmentStatus.Active &&
            row.CoverageStartDate <= today && (row.CoverageEndDate is null || row.CoverageEndDate >= today)).ToArray();
        var requestsByEmployee = (await requests.RequestsAsync(company, null, null, ct)).Where(row => Includes(row.EmployeeId)).ToArray();
        var confirmed = requestsByEmployee.Where(row => row.SettlementStatus == BenefitSettlementStatus.Confirmed &&
            row.OccurrenceDate >= start && row.OccurrenceDate <= through).ToArray();
        var currencies = new Dictionary<Guid, string>();
        foreach (var plan in confirmed.Select(row => row.PlanId).Distinct())
        {
            var revisions = await catalog.RevisionsAsync(company, plan, ct);
            foreach (var revision in revisions) currencies[revision.Id] = revision.Definition().Currency;
        }
        var settled = confirmed.GroupBy(row => currencies.GetValueOrDefault(row.PlanRevisionId, "PHP"))
            .Select(group => new BenefitSettlementSummary(group.Key, group.Sum(row => row.ApprovedAmount ?? 0m))).ToArray();
        var queue = await review.QueueAsync(company, 30, ct);
        var premiums = active.GroupBy(row => row.Definition().Currency).OrderBy(group => group.Key)
            .Select(group => new BenefitPremiumSummary(group.Key, group.Sum(row => row.EmployerPremiumAmount),
                group.Sum(row => row.EmployeePremiumAmount))).ToArray();
        var utilization = (await ledger.UtilizationAsync(company, start, through, ct))
            .Where(row => coverage.ContainsKey(row.EnrollmentId)).Select(row =>
            {
                var enrollment = coverage[row.EnrollmentId];
                return new BenefitUtilizationSummary(enrollment.CategoryName,
                    people.GetValueOrDefault(enrollment.EmployeeId)?.DepartmentName ?? "Unassigned",
                    row.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    row.Unit == BenefitEntitlementUnit.Currency ? enrollment.Definition().Currency : "Quantity", row.Amount);
            }).GroupBy(row => (row.Category, row.Department, row.Month, row.Unit))
            .Select(group => new BenefitUtilizationSummary(group.Key.Category, group.Key.Department,
                group.Key.Month, group.Key.Unit, group.Sum(row => row.Amount)))
            .OrderBy(row => row.Month).ThenBy(row => row.Category).ThenBy(row => row.Department).ToArray();
        return new(today, start, through, activePlans, active.Length,
            queue.EnrollmentCandidates.Count(row => Includes(row.EmployeeId) && row.EligiblePlans.Length > 0),
            requestsByEmployee.Count(row => row.Status is BenefitRequestStatus.Submitted or BenefitRequestStatus.UnderApproval),
            requestsByEmployee.Count(row => row.SettlementStatus == BenefitSettlementStatus.Pending),
            active.Count(row => row.CoverageEndDate <= today.AddDays(30)),
            departmentOptions, premiums, utilization, settled);
    }
}
