using Benefits.Domain;

namespace Benefits.Application;

public sealed record BenefitLifecycleReference(string Kind, Guid Id, string Label, DateOnly? EffectiveDate = null);
public interface IBenefitLifecycleSources
{
    Task<BenefitLifecycleReference[]> ReferencesAsync(Guid company, Guid employee, DateOnly today, bool includePerformance,
        CancellationToken ct);
}

public sealed record BenefitCoverageReviewItem(Guid EnrollmentId, Guid EmployeeId, string EmployeeName,
    string PlanName, DateOnly? CoverageEnd, DateOnly? RenewalDue, BenefitEnrollmentStatus Status,
    string[] Reasons, int OutstandingRequests);
public sealed record BenefitEnrollmentReviewItem(Guid EmployeeId, string EmployeeName, DateOnly EmploymentStart,
    string[] EligiblePlans, bool StatutoryVerificationDue);
public sealed record BenefitCoverageReviewView(DateOnly AsOf, BenefitCoverageReviewItem[] Coverage,
    BenefitEnrollmentReviewItem[] EnrollmentCandidates);
public sealed record BenefitCoverageReviewInput(Guid OperationId, byte[] RowVersion, string Reason,
    Guid? PerformanceResultId = null);

public sealed class BenefitCoverageReviewService(IBenefitsAccess access, IBenefitsDirectory directory,
    IBenefitCatalog catalog, IBenefitEligibilityStore eligibility, IBenefitEnrollmentStore enrollments,
    IBenefitRequestStore requests, IBenefitEntitlementStore transactions, IBenefitLifecycleSources sources,
    TimeProvider clock)
{
    public async Task<BenefitCoverageReviewView> QueueAsync(int withinDays, CancellationToken ct)
    {
        var company = access.Require(BenefitsPermissions.EnrollmentsRead, false).CompanyId;
        return await QueueAsync(company, withinDays, ct);
    }

    internal async Task<BenefitCoverageReviewView> QueueAsync(Guid company, int withinDays, CancellationToken ct)
    {
        if (withinDays is < 0 or > 180) throw new ArgumentException("Select a review window from 0 to 180 days.");
        var today = await directory.TodayAsync(company, ct);
        var through = today.AddDays(withinDays);
        var employment = (await directory.EmploymentsAsync(company, ct)).ToDictionary(row => row.EmployeeId);
        var plans = (await catalog.PlansAsync(company, ct)).ToDictionary(row => row.Id);
        var open = (await enrollments.EnrollmentsAsync(company, null, null, ct))
            .Where(row => row.Status <= BenefitEnrollmentStatus.Suspended).ToArray();
        var exemptions = new Dictionary<Guid, BenefitEligibilityException[]>();
        foreach (var plan in plans.Values)
            exemptions[plan.Id] = await eligibility.EligibilityExceptionsAsync(company, plan.Id, ct);
        var outstanding = (await requests.RequestsAsync(company, null, null, ct))
            .Where(row => row.Status is BenefitRequestStatus.Submitted or BenefitRequestStatus.UnderApproval
                || row.SettlementStatus == BenefitSettlementStatus.Pending)
            .ToLookup(row => row.EmployeeId);
        var coverage = open.Select(row =>
        {
            var definition = row.Definition();
            var person = employment.GetValueOrDefault(row.EmployeeId);
            var reasons = new List<string>();
            var renewal = RenewalDue(row.CoverageStartDate, row.CoverageEndDate, definition.RenewalFrequency);
            if (row.CoverageEndDate <= through) reasons.Add(row.CoverageEndDate < today ? "Coverage ended" : "Coverage ending");
            if (renewal <= through) reasons.Add("Renewal due");
            if (plans.GetValueOrDefault(row.PlanId) is { } plan && plan.PublishedRevision > row.PlanRevisionNumber)
                reasons.Add("New plan revision available");
            if (person is null || person.IsArchived || person.SeparationDate <= through)
                reasons.Add("Employment separation review");
            else if (row.CoverageStartDate <= today &&
                !BenefitEligibilityService.Evaluate(definition, person, today, exemptions.GetValueOrDefault(row.PlanId) ?? []).Eligible)
                reasons.Add("Eligibility changed");
            return new BenefitCoverageReviewItem(row.Id, row.EmployeeId, person?.FullName ?? "Archived employment",
                definition.Name, row.CoverageEndDate, renewal, row.Status, reasons.ToArray(), outstanding[row.EmployeeId].Count());
        }).Where(row => row.Reasons.Length > 0).OrderBy(row => row.CoverageEnd).ThenBy(row => row.EmployeeName).ToArray();

        var activePairs = open.Where(row => row.CoverageEndDate is null || row.CoverageEndDate >= today)
            .Select(row => (row.EmployeeId, row.PlanId)).ToHashSet();
        var published = plans.Values.Where(row => row.Status == BenefitPlanStatus.Published)
            .Select(row => (row.Id, Definition: row.Definition())).ToArray();
        var verified = (await eligibility.MembershipsAsync(company, null, ct))
            .Where(row => row.VerificationStatus == BenefitVerificationStatus.Verified &&
                row.Program is BenefitStatutoryProgram.Sss or BenefitStatutoryProgram.PhilHealth or BenefitStatutoryProgram.PagIbig)
            .ToLookup(row => row.EmployeeId);
        var candidates = employment.Values.Where(person => !person.IsArchived && person.StatusAllowsAccess &&
            (person.SeparationDate is null || person.SeparationDate > today) && person.CurrentEmploymentStartDate <= today)
            .Select(person => new BenefitEnrollmentReviewItem(person.EmployeeId, person.FullName, person.CurrentEmploymentStartDate,
                published.Where(plan => !activePairs.Contains((person.EmployeeId, plan.Id)) &&
                    BenefitEligibilityService.Evaluate(plan.Definition, person, today, exemptions[plan.Id]).Eligible)
                    .Select(plan => plan.Definition.Name).Order().ToArray(),
                person.CurrentEmploymentStartDate >= today.AddDays(-90) &&
                    verified[person.EmployeeId].Select(row => row.Program).Distinct().Count() < 3))
            .Where(row => row.EligiblePlans.Length > 0 || row.StatutoryVerificationDue)
            .OrderByDescending(row => row.EmploymentStart).ThenBy(row => row.EmployeeName).ToArray();
        return new(today, coverage, candidates);
    }

    public async Task<BenefitLifecycleReference[]> ReferencesAsync(Guid employee, Guid? enrollmentId, CancellationToken ct)
    {
        var company = access.Require(BenefitsPermissions.EnrollmentsRead, false).CompanyId;
        _ = await directory.EmploymentAsync(company, employee, ct) ?? throw new KeyNotFoundException();
        var performance = false;
        if (enrollmentId is Guid id)
        {
            var enrollment = await enrollments.EnrollmentAsync(company, id, ct) ?? throw new KeyNotFoundException();
            if (enrollment.EmployeeId != employee) throw new KeyNotFoundException();
            performance = enrollment.Definition().AllowsPerformanceReference;
        }
        return await sources.ReferencesAsync(company, employee, await directory.TodayAsync(company, ct), performance, ct);
    }

    public Task<BenefitEnrollmentHistoryView> ReviewAsync(Guid id, BenefitCoverageReviewInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsManage, true);
        if (input.OperationId == Guid.Empty || !BenefitValidation.Required(input.Reason, 1000))
            throw new ArgumentException("Provide an operation identifier and review reason.");
        return transactions.InTransactionAsync(actor.CompanyId, async () =>
        {
            var enrollment = await enrollments.EnrollmentAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            var past = (await enrollments.HistoryAsync(actor.CompanyId, id, ct)).FirstOrDefault(x => x.Id == input.OperationId);
            if (past is not null) return BenefitEnrollmentHistoryView.From(past);
            if (input.RowVersion is null || !enrollment.RowVersion.SequenceEqual(input.RowVersion))
                throw new InvalidOperationException("Record changed. Reload and try again.");
            string? details = null;
            if (input.PerformanceResultId is Guid performance)
            {
                if (!enrollment.Definition().AllowsPerformanceReference)
                    throw new InvalidOperationException("This plan revision does not permit performance references.");
                var today = await directory.TodayAsync(actor.CompanyId, ct);
                if (!(await sources.ReferencesAsync(actor.CompanyId, enrollment.EmployeeId, today, true, ct))
                    .Any(row => row.Kind == "Performance" && row.Id == performance))
                    throw new KeyNotFoundException("The specified finalized performance record is unavailable.");
                details = $"Finalized performance result {performance}.";
            }
            var review = new BenefitEnrollmentHistory(actor.CompanyId, id, "Coverage reviewed", enrollment.Status,
                enrollment.Status, input.Reason, details, actor.UserId, clock.GetUtcNow(), input.OperationId);
            enrollments.Add(review);
            await enrollments.SaveAsync(ct);
            return BenefitEnrollmentHistoryView.From(review);
        }, ct);
    }

    internal static DateOnly? RenewalDue(DateOnly start, DateOnly? end, BenefitRenewalFrequency frequency)
    {
        if (frequency == BenefitRenewalFrequency.None) return null;
        if (end.HasValue) return end;
        var months = frequency switch
        {
            BenefitRenewalFrequency.Monthly => 1,
            BenefitRenewalFrequency.Quarterly => 3,
            BenefitRenewalFrequency.Semiannual => 6,
            _ => 12
        };
        return start.Year == 9999 ? null : start.AddMonths(months);
    }
}
