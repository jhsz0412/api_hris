using System.Globalization;
using System.Text;
using Benefits.Domain;

namespace Benefits.Application;

public interface IBenefitHandoffStore
{
    Task<BenefitHandoff[]> HandoffsAsync(Guid company, CancellationToken ct);
    Task<BenefitHandoff?> LatestAsync(Guid company, BenefitHandoffKind kind, Guid source, CancellationToken ct);
    Task<BenefitEntitlementPeriod?> PeriodAsync(Guid company, Guid id, CancellationToken ct);
    void Add(BenefitHandoff handoff);
    Task SaveAsync(CancellationToken ct);
}

public sealed record BenefitHandoffInput(BenefitHandoffKind Kind, Guid SourceId);
public sealed record BenefitHandoffView(Guid Id, Guid SourceId, BenefitHandoffKind Kind, int Version, int SchemaVersion,
    BenefitHandoffTerms Terms, DateTime CreatedAtUtc, string ReconciliationStatus, string? SettlementReference);

public sealed class BenefitHandoffService(IBenefitsAccess access, IBenefitHandoffStore handoffs,
    IBenefitEntitlementStore ledger, IBenefitEnrollmentStore enrollments, IBenefitRequestStore requests,
    IBenefitCatalog catalog, IBenefitsDirectory directory, TimeProvider clock)
{
    public async Task<BenefitHandoffView[]> ListAsync(CancellationToken ct)
    {
        var company = access.Require(BenefitsPermissions.HandoffRead, false).CompanyId;
        return await ListAsync(company, ct);
    }

    public Task<Guid> PrepareAsync(BenefitHandoffInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.HandoffManage, true);
        var company = actor.CompanyId;
        return ledger.InTransactionAsync(company, async () =>
        {
            if (input.SourceId == Guid.Empty || !Enum.IsDefined(input.Kind))
                throw new ArgumentException("Select a source record and handoff type.");
            var terms = await SourceTermsAsync(company, input.Kind, input.SourceId, ct);
            var latest = await handoffs.LatestAsync(company, input.Kind, input.SourceId, ct);
            if (latest?.Terms() == terms) return latest.Id;
            var entry = new BenefitHandoff(company, input.Kind, input.SourceId, (latest?.Version ?? 0) + 1,
                terms, actor.UserId, clock.GetUtcNow());
            handoffs.Add(entry);
            await handoffs.SaveAsync(ct);
            return entry.Id;
        }, ct);
    }

    public async Task<string> ExportAsync(CancellationToken ct)
    {
        var company = access.Require(BenefitsPermissions.HandoffRead, false).CompanyId;
        var rows = await ListAsync(company, ct);
        var csv = new StringBuilder("handoff_id,company_id,schema_version,source_version,kind,source_id,employment_id,plan_revision_id,enrollment_id,effective_from,effective_to,currency,amount,employee_premium,employer_premium,employee_contribution_type,employee_contribution_value,employer_contribution_type,employer_contribution_value\r\n");
        foreach (var row in rows.Where(x => x.ReconciliationStatus == "Pending"))
        {
            var terms = row.Terms;
            csv.Append(CultureInfo.InvariantCulture,
                $"{row.Id},{company},{row.SchemaVersion},{row.Version},{row.Kind},{row.SourceId},{terms.EmployeeId},{terms.PlanRevisionId},{terms.EnrollmentId},{terms.EffectiveFrom:yyyy-MM-dd},{terms.EffectiveTo:yyyy-MM-dd},{terms.Currency},{terms.Amount},{terms.EmployeePremium},{terms.EmployerPremium},{terms.EmployeeContribution?.Type},{terms.EmployeeContribution?.Value},{terms.EmployerContribution?.Type},{terms.EmployerContribution?.Value}\r\n");
        }
        return csv.ToString();
    }

    private async Task<BenefitHandoffView[]> ListAsync(Guid company, CancellationToken ct)
    {
        var rows = (await handoffs.HandoffsAsync(company, ct)).GroupBy(x => (x.Kind, x.SourceId))
            .Select(group => group.OrderByDescending(x => x.Version).First()).ToArray();
        var claims = (await requests.RequestsAsync(company, null, BenefitRequestStatus.Approved, ct)).ToDictionary(x => x.Id);
        var coverage = (await enrollments.EnrollmentsAsync(company, null, null, ct)).ToDictionary(x => x.Id);
        var today = await directory.TodayAsync(company, ct);
        return rows.Select(row =>
        {
            var terms = row.Terms();
            var status = "Pending";
            string? reference = null;
            if (row.Kind == BenefitHandoffKind.Reimbursement)
            {
                var claim = claims.GetValueOrDefault(row.SourceId);
                status = claim?.SettlementStatus switch
                {
                    BenefitSettlementStatus.Confirmed => "Confirmed",
                    BenefitSettlementStatus.Pending => "Pending",
                    _ => "Ineligible for export"
                };
                reference = claim?.SettlementReference;
            }
            else if (terms.EnrollmentId is not Guid enrollmentId || !coverage.TryGetValue(enrollmentId, out var enrollment) ||
                !Current(enrollment, today) || row.Kind != BenefitHandoffKind.RecurringAllowance && terms != PremiumTerms(enrollment, row.Kind))
                status = "Review required";
            return new BenefitHandoffView(row.Id, row.SourceId, row.Kind, row.Version, row.SchemaVersion, terms,
                row.CreatedAtUtc, status, reference);
        }).OrderByDescending(row => row.CreatedAtUtc).ToArray();
    }

    private async Task<BenefitHandoffTerms> SourceTermsAsync(Guid company, BenefitHandoffKind kind, Guid source, CancellationToken ct)
    {
        if (kind == BenefitHandoffKind.Reimbursement)
        {
            var request = await requests.RequestAsync(company, source, false, ct) ?? throw new KeyNotFoundException();
            if (!request.IsClaim || request.Status != BenefitRequestStatus.Approved || !request.ApprovedAmount.HasValue ||
                request.SettlementStatus != BenefitSettlementStatus.Pending)
                throw new InvalidOperationException("Only approved, unsettled monetary claims are eligible for handoff.");
            if (request.EntitlementId is Guid claimEntitlement &&
                (await ledger.EntitlementAsync(company, claimEntitlement, ct))?.Unit != BenefitEntitlementUnit.Currency)
                throw new InvalidOperationException("Quantity-based claims are ineligible for payroll handoff.");
            var revisions = await catalog.RevisionsAsync(company, request.PlanId, ct);
            var terms = revisions.Single(x => x.Id == request.PlanRevisionId).Definition();
            return new(request.EmployeeId, request.PlanRevisionId, request.EnrollmentId, request.OccurrenceDate,
                request.OccurrenceDate, terms.Currency, request.ApprovedAmount, 0, 0);
        }

        var today = await directory.TodayAsync(company, ct);
        if (kind == BenefitHandoffKind.RecurringAllowance)
        {
            var period = await handoffs.PeriodAsync(company, source, ct) ?? throw new KeyNotFoundException();
            var entitlement = await ledger.EntitlementAsync(company, period.EntitlementId, ct) ?? throw new KeyNotFoundException();
            var enrollment = await enrollments.EnrollmentAsync(company, entitlement.EnrollmentId, ct) ?? throw new KeyNotFoundException();
            if (!Current(enrollment, today) || !entitlement.IsActive || entitlement.Unit != BenefitEntitlementUnit.Currency ||
                entitlement.PeriodType == BenefitEntitlementPeriodType.OneTime || period.GrantAmount <= 0 ||
                enrollment.AdministrationMethod != BenefitAdministrationMethod.CashAllowance)
                throw new InvalidOperationException("Only a granted period of an active recurring allowance is eligible.");
            var effective = period.PeriodStartDate < entitlement.EffectiveFrom ? entitlement.EffectiveFrom : period.PeriodStartDate;
            return new(enrollment.EmployeeId, enrollment.PlanRevisionId, enrollment.Id, effective, period.PeriodEndDate,
                enrollment.Definition().Currency, period.GrantAmount, 0, 0);
        }

        var coverage = await enrollments.EnrollmentAsync(company, source, ct) ?? throw new KeyNotFoundException();
        if (!Current(coverage, today)) throw new InvalidOperationException("Select an active benefit enrollment.");
        if (coverage.AdministrationMethod == BenefitAdministrationMethod.GovernmentStatutory)
            throw new InvalidOperationException("Statutory memberships are outside the payroll handoff.");
        var premium = PremiumTerms(coverage, kind);
        if (kind == BenefitHandoffKind.EmployeeDeduction && premium.EmployeePremium <= 0 &&
                premium.EmployeeContribution?.Type is not (BenefitContributionType.PercentageOfBasicSalary
                    or BenefitContributionType.PercentageOfPremium) ||
            kind == BenefitHandoffKind.PremiumArrangement && premium.EmployeePremium <= 0 && premium.EmployerPremium <= 0 &&
                premium.EmployeeContribution?.Type == BenefitContributionType.None &&
                premium.EmployerContribution?.Type == BenefitContributionType.None)
            throw new InvalidOperationException("The enrollment has no applicable contribution arrangement.");
        return premium;
    }

    private static bool Current(BenefitEnrollment enrollment, DateOnly today) =>
        enrollment.Status == BenefitEnrollmentStatus.Active && enrollment.CoverageStartDate <= today &&
        (enrollment.CoverageEndDate is null || enrollment.CoverageEndDate >= today);

    private static BenefitHandoffTerms PremiumTerms(BenefitEnrollment enrollment, BenefitHandoffKind kind)
    {
        var definition = enrollment.Definition();
        return new(enrollment.EmployeeId, enrollment.PlanRevisionId, enrollment.Id, enrollment.CoverageStartDate,
            enrollment.CoverageEndDate, definition.Currency,
            kind == BenefitHandoffKind.EmployeeDeduction && enrollment.EmployeePremiumAmount > 0 ? enrollment.EmployeePremiumAmount : null,
            enrollment.EmployeePremiumAmount, enrollment.EmployerPremiumAmount,
            definition.EmployeeContribution, definition.EmployerContribution);
    }
}
