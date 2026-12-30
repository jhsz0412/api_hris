using Benefits.Domain;

namespace Benefits.Application;

public interface IBenefitEligibilityStore
{
    Task<BenefitEligibilityException[]> EligibilityExceptionsAsync(Guid companyId, Guid planId, CancellationToken ct);
    Task<BenefitEligibilityException?> EligibilityExceptionAsync(Guid companyId, Guid planId, Guid id, CancellationToken ct);
    void Add(BenefitEligibilityException value);
    Task<BenefitStatutoryMembership[]> MembershipsAsync(Guid companyId, Guid? employeeId, CancellationToken ct);
    Task<BenefitStatutoryMembership?> MembershipAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<bool> MembershipExistsAsync(Guid companyId, Guid employeeId, BenefitStatutoryProgram program, Guid? exceptId,
        CancellationToken ct);
    void Add(BenefitStatutoryMembership value);
    Task RecordMembershipRevealAsync(Guid companyId, Guid membershipId, Guid actorUserId, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

public sealed record BenefitEligibilityResult(bool Eligible, string[] Reasons, DateOnly? EligibleDate,
    DateOnly? EarliestCoverageDate, int WaitingPeriodDays, string? ExceptionApplied);
public sealed record BenefitEligibilityPreviewItem(BenefitEmployment Employment, BenefitEligibilityResult Result);
public sealed record BenefitEligibilityPreview(Guid PlanId, string PlanCode, string PlanName, int PlanStatus,
    DateOnly AsOf, int WaitingPeriodDays, BenefitEligibilityPreviewItem[] Items);
public sealed record BenefitEligiblePlanView(BenefitPlanView Plan, BenefitEligibilityResult Eligibility);
public sealed record BenefitEligibilityExceptionInput(Guid EmployeeId, BenefitExceptionType ExceptionType,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, string Reason, bool IsActive, byte[]? RowVersion);
public sealed record BenefitEligibilityExceptionView(Guid Id, Guid PlanId, Guid EmployeeId, string EmployeeName,
    string EmployeeNumber, BenefitExceptionType ExceptionType, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    string Reason, bool IsActive, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed class BenefitEligibilityService(IBenefitCatalog catalog, IBenefitEligibilityStore store,
    IBenefitsAccess access, IBenefitsDirectory directory)
{
    public static BenefitEligibilityResult Evaluate(BenefitPlanDefinition definition, BenefitEmployment employment,
        DateOnly asOf, IEnumerable<BenefitEligibilityException> exceptions)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(employment);
        var rules = definition.Eligibility ?? new BenefitEligibilityRules();
        var blockers = new List<string>();
        var eligibleDate = definition.EffectiveFrom;
        var tenureDate = employment.CurrentEmploymentStartDate.AddDays(rules.MinimumTenureDays);
        if (tenureDate > eligibleDate) eligibleDate = tenureDate;
        if (rules.RequiresRegularization && employment.RegularizationDate is DateOnly regularized && regularized > eligibleDate)
            eligibleDate = regularized;

        var active = true;
        if (employment.IsArchived)
        {
            blockers.Add("Employment record is archived.");
            active = false;
        }
        if (employment.CurrentEmploymentStartDate > asOf)
        {
            blockers.Add($"Employment starts on {employment.CurrentEmploymentStartDate:yyyy-MM-dd}.");
            active = false;
        }
        if (employment.SeparationDate is DateOnly separated && separated < asOf)
        {
            blockers.Add($"Employment separated on {separated:yyyy-MM-dd}.");
            active = false;
        }

        var applicable = exceptions
            .Where(item => item.EmployeeId == employment.EmployeeId && item.AppliesOn(asOf))
            .ToArray();
        // An active denial always blocks; otherwise the most recently maintained exception applies.
        var exception = applicable.Where(item => item.ExceptionType == BenefitExceptionType.Deny)
            .OrderByDescending(item => item.UpdatedAtUtc ?? item.CreatedAtUtc)
            .ThenByDescending(item => item.CreatedAtUtc)
            .FirstOrDefault()
            ?? applicable.OrderByDescending(item => item.UpdatedAtUtc ?? item.CreatedAtUtc)
                .ThenByDescending(item => item.CreatedAtUtc)
                .FirstOrDefault();
        if (exception?.ExceptionType == BenefitExceptionType.Deny)
        {
            blockers.Add($"Eligibility denied by individual exception: {exception.Reason}");
            return new(false, blockers.ToArray(), null, null, rules.WaitingPeriodDays,
                $"Deny: {exception.Reason}");
        }
        if (exception?.ExceptionType == BenefitExceptionType.Allow && active && employment.StatusAllowsAccess &&
            employment.CurrentEmploymentStartDate <= asOf && definition.EffectiveFrom <= asOf &&
            (definition.EffectiveTo is null || definition.EffectiveTo >= asOf))
        {
            var allowedFrom = new[] { exception.EffectiveFrom, employment.CurrentEmploymentStartDate, definition.EffectiveFrom }.Max();
            var earliestAllow = allowedFrom.AddDays(rules.WaitingPeriodDays);
            return new(true, [$"Eligibility granted by individual exception: {exception.Reason}"], allowedFrom,
                earliestAllow, rules.WaitingPeriodDays, $"Allow: {exception.Reason}");
        }

        if (asOf < definition.EffectiveFrom)
            blockers.Add($"Plan is effective from {definition.EffectiveFrom:yyyy-MM-dd}.");
        if (definition.EffectiveTo is DateOnly ended && asOf > ended)
            blockers.Add($"Plan ended on {ended:yyyy-MM-dd}.");
        var statuses = rules.EmploymentStatuses();
        if (statuses.Length > 0)
        {
            if (!statuses.Contains(employment.EmploymentStatusId))
                blockers.Add("Employment status is not eligible for this plan.");
            else if (!employment.StatusAllowsAccess)
                blockers.Add("Employment status does not allow active coverage.");
        }
        else if (!employment.StatusAllowsAccess)
        {
            blockers.Add("Employment status does not allow active coverage.");
        }
        if (rules.Departments() is { Length: > 0 } departments && !departments.Contains(employment.DepartmentId))
            blockers.Add("Department is not eligible for this plan.");
        if (rules.Positions() is { Length: > 0 } positions && !positions.Contains(employment.PositionId))
            blockers.Add("Position is not eligible for this plan.");
        if (rules.EmploymentTypes() is { Length: > 0 } types && !types.Contains(employment.EmploymentTypeId))
            blockers.Add("Employment type or classification is not eligible for this plan.");
        if (rules.MinimumTenureDays > 0 && asOf < tenureDate)
            blockers.Add($"Minimum tenure of {rules.MinimumTenureDays} days is not yet met.");
        if (rules.RequiresRegularization)
        {
            if (employment.RegularizationDate is not DateOnly regularizedOn)
                blockers.Add("Regularization is required for this plan.");
            else if (regularizedOn > asOf)
                blockers.Add($"Regularization is effective from {regularizedOn:yyyy-MM-dd}.");
        }
        var eligible = active && blockers.Count == 0 && asOf >= eligibleDate;
        var earliest = eligibleDate.AddDays(rules.WaitingPeriodDays);
        return new(eligible, eligible ? [] : blockers.ToArray(), eligibleDate, earliest, rules.WaitingPeriodDays, null);
    }

    public async Task<BenefitDirectoryOptions> DirectoryOptionsAsync(CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.PlansRead, false);
        return await directory.OptionsAsync(actor.CompanyId, ct);
    }

    public async Task<BenefitEmployment[]> EmployeesAsync(CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EmployeesRead, false);
        return (await directory.EmploymentsAsync(actor.CompanyId, ct)).OrderBy(x => x.EmployeeNumber).ToArray();
    }

    public async Task<BenefitEligibilityPreview> PreviewAsync(Guid planId, DateOnly? asOfDate, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.PlansRead, false);
        var plan = await catalog.PlanAsync(actor.CompanyId, planId, ct) ?? throw new KeyNotFoundException();
        var asOf = asOfDate ?? await directory.TodayAsync(actor.CompanyId, ct);
        if (asOf == default) throw new ArgumentException("Provide a valid preview date.");
        var definition = plan.Definition();
        var exceptions = await store.EligibilityExceptionsAsync(actor.CompanyId, planId, ct);
        var items = (await directory.EmploymentsAsync(actor.CompanyId, ct)).OrderBy(x => x.EmployeeNumber)
            .Select(employment => new BenefitEligibilityPreviewItem(employment,
                Evaluate(definition, employment, asOf, exceptions))).ToArray();
        return new(plan.Id, plan.Code, definition.Name, (int)plan.Status, asOf,
            definition.Eligibility?.WaitingPeriodDays ?? 0, items);
    }

    public async Task<BenefitEligiblePlanView[]> DiscoverAsync(Guid employeeId, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EmployeesRead, false);
        return await DiscoverCoreAsync(actor.CompanyId, employeeId, ct);
    }

    public async Task<BenefitEligiblePlanView[]> DiscoverOwnAsync(CancellationToken ct)
    {
        var actor = access.RequireOwn(BenefitsPermissions.SelfOwn);
        if (actor.EmployeeId is not Guid employeeId) throw new UnauthorizedAccessException();
        var results = await DiscoverCoreAsync(actor.CompanyId, employeeId, ct);
        return results.Select(row => row with
        {
            Plan = row.Plan with { Definition = row.Plan.Definition with { Notes = null } },
            Eligibility = RedactException(row.Eligibility)
        }).ToArray();
    }

    private static BenefitEligibilityResult RedactException(BenefitEligibilityResult result) =>
        result.ExceptionApplied is null ? result : result with
        {
            Reasons = result.Reasons.Select(reason => reason.StartsWith("Eligibility denied by individual exception:")
                ? "An individual eligibility exception applies."
                : reason.StartsWith("Eligibility granted by individual exception:")
                    ? "An individual eligibility exception applies." : reason).ToArray(),
            ExceptionApplied = null
        };

    private async Task<BenefitEligiblePlanView[]> DiscoverCoreAsync(Guid company, Guid employeeId, CancellationToken ct)
    {
        var employment = await directory.EmploymentAsync(company, employeeId, ct) ?? throw new KeyNotFoundException();
        var today = await directory.TodayAsync(company, ct);
        var plans = (await catalog.PlansAsync(company, ct)).Where(x => x.Status == BenefitPlanStatus.Published)
            .OrderBy(x => x.Code).ToArray();
        var result = new List<BenefitEligiblePlanView>(plans.Length);
        foreach (var plan in plans)
        {
            var exceptions = await store.EligibilityExceptionsAsync(company, plan.Id, ct);
            result.Add(new(BenefitPlanView.From(plan),
                Evaluate(plan.Definition(), employment, today, exceptions)));
        }
        return result.ToArray();
    }

    public async Task<BenefitEligibilityExceptionView[]> ExceptionsAsync(Guid planId, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EmployeesRead, false);
        _ = await catalog.PlanAsync(actor.CompanyId, planId, ct) ?? throw new KeyNotFoundException();
        var exceptions = await store.EligibilityExceptionsAsync(actor.CompanyId, planId, ct);
        var employments = (await directory.EmploymentsAsync(actor.CompanyId, ct)).ToDictionary(x => x.EmployeeId);
        return exceptions.OrderBy(x => x.EmployeeId).Select(item =>
        {
            var employment = employments.GetValueOrDefault(item.EmployeeId);
            return new BenefitEligibilityExceptionView(item.Id, item.PlanId, item.EmployeeId,
                employment?.FullName ?? "Unknown employee", employment?.EmployeeNumber ?? "", item.ExceptionType,
                item.EffectiveFrom, item.EffectiveTo, item.Reason, item.IsActive, item.CreatedAtUtc,
                item.UpdatedAtUtc, item.RowVersion);
        }).ToArray();
    }

    public async Task<BenefitEligibilityExceptionView> SaveExceptionAsync(Guid planId, Guid? id,
        BenefitEligibilityExceptionInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EmployeesManage, true);
        _ = await catalog.PlanAsync(actor.CompanyId, planId, ct) ?? throw new KeyNotFoundException();
        var employment = await directory.EmploymentAsync(actor.CompanyId, input.EmployeeId, ct)
            ?? throw new ArgumentException("Select an employee from this company.");
        BenefitEligibilityException exception;
        if (id is Guid key)
        {
            exception = await store.EligibilityExceptionAsync(actor.CompanyId, planId, key, ct)
                ?? throw new KeyNotFoundException();
            if (input.RowVersion is null || !exception.RowVersion.SequenceEqual(input.RowVersion))
                throw new InvalidOperationException("Record changed. Reload and try again.");
            exception.Update(input.ExceptionType, input.EffectiveFrom, input.EffectiveTo, input.Reason, input.IsActive);
        }
        else
        {
            exception = new BenefitEligibilityException(actor.CompanyId, planId, input.EmployeeId,
                input.ExceptionType, input.EffectiveFrom, input.EffectiveTo, input.Reason, input.IsActive);
            store.Add(exception);
        }
        await store.SaveAsync(ct);
        return new(exception.Id, exception.PlanId, exception.EmployeeId, employment.FullName,
            employment.EmployeeNumber, exception.ExceptionType, exception.EffectiveFrom, exception.EffectiveTo,
            exception.Reason, exception.IsActive, exception.CreatedAtUtc, exception.UpdatedAtUtc, exception.RowVersion);
    }
}
