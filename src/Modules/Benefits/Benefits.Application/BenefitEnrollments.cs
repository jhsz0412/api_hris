using System.Globalization;
using Benefits.Domain;

namespace Benefits.Application;

public interface IBenefitEnrollmentStore
{
    Task<BenefitEnrollment[]> EnrollmentsAsync(Guid companyId, Guid? employeeId, Guid? planId, CancellationToken ct);
    Task<BenefitEnrollment?> EnrollmentAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<BenefitEnrollmentDependent[]> DependentsAsync(Guid companyId, Guid[] enrollmentIds, CancellationToken ct);
    Task<BenefitEnrollmentDependent?> DependentAsync(Guid companyId, Guid enrollmentId, Guid id, CancellationToken ct);
    Task<BenefitEnrollmentHistory[]> HistoryAsync(Guid companyId, Guid enrollmentId, CancellationToken ct);
    void Add(BenefitEnrollment value);
    void Add(BenefitEnrollmentDependent value);
    void Add(BenefitEnrollmentHistory value);
    Task SaveAsync(CancellationToken ct);
}

public sealed record BenefitEnrollmentDependentSelection(Guid DependentId, decimal AdditionalPremiumAmount = 0m,
    string? DocumentReference = null, DateOnly? CoverageStartDate = null, DateOnly? CoverageEndDate = null,
    decimal? CoverageLimit = null);
public sealed record BenefitEnrollmentInput(Guid EmployeeId, Guid PlanId, DateOnly CoverageStartDate,
    DateOnly? CoverageEndDate, string? ProviderReference, BenefitPremiumArrangement PremiumArrangement,
    decimal EmployeePremiumAmount, decimal EmployerPremiumAmount,
    BenefitEnrollmentDependentSelection[]? Dependents = null);
public sealed record BenefitEnrollmentBulkInput(Guid PlanId, Guid[] EmployeeIds, DateOnly CoverageStartDate,
    DateOnly? CoverageEndDate, string? ProviderReference, BenefitPremiumArrangement PremiumArrangement,
    decimal EmployeePremiumAmount, decimal EmployerPremiumAmount);
public sealed record BenefitEnrollmentUpdateInput(DateOnly CoverageStartDate, DateOnly? CoverageEndDate,
    string? ProviderReference, BenefitPremiumArrangement PremiumArrangement, decimal EmployeePremiumAmount,
    decimal EmployerPremiumAmount, byte[]? RowVersion);
public sealed record BenefitEnrollmentActionInput(byte[] RowVersion, string? Reason = null,
    DateOnly? EffectiveDate = null, Guid? OperationId = null);
public sealed record BenefitEnrollmentDependentInput(Guid DependentId, decimal AdditionalPremiumAmount,
    string? DocumentReference, DateOnly? CoverageStartDate = null, DateOnly? CoverageEndDate = null,
    decimal? CoverageLimit = null);
public sealed record BenefitEnrollmentDependentUpdateInput(decimal AdditionalPremiumAmount, string? DocumentReference,
    BenefitVerificationStatus VerificationStatus, string? Notes, byte[]? RowVersion, bool UpdateCoverage = false,
    DateOnly? CoverageStartDate = null, DateOnly? CoverageEndDate = null, decimal? CoverageLimit = null);

public sealed record BenefitEnrollmentDependentView(Guid Id, Guid OrganizationDependentId, string FullName,
    string Relationship, DateOnly? DateOfBirth, string? SexCode, decimal AdditionalPremiumAmount,
    BenefitVerificationStatus VerificationStatus, string? DocumentReference, string? Notes, DateTime? VerifiedAtUtc,
    Guid? VerifiedByUserId, byte[] RowVersion, DateOnly? CoverageStartDate = null, DateOnly? CoverageEndDate = null,
    decimal? CoverageLimit = null)
{
    public static BenefitEnrollmentDependentView From(BenefitEnrollmentDependent x, BenefitEnrollment parent) =>
        new(x.Id, x.OrganizationDependentId, x.FullName, x.Relationship, x.DateOfBirth, x.SexCode,
            x.AdditionalPremiumAmount, x.VerificationStatus, x.DocumentReference, x.Notes, x.VerifiedAtUtc,
            x.VerifiedByUserId, x.RowVersion, x.CoverageStartDate ?? parent.CoverageStartDate,
            parent.CoverageEndDate is DateOnly parentEnd &&
                (x.CoverageEndDate is null || x.CoverageEndDate > parentEnd) ? parentEnd : x.CoverageEndDate, x.CoverageLimit);
}

public sealed record BenefitEnrollmentView(Guid Id, Guid EmployeeId, string EmployeeName, string EmployeeNumber,
    Guid PlanId, string PlanCode, string PlanName, Guid PlanRevisionId, int PlanRevisionNumber,
    string CategoryName, string BenefitTypeName, BenefitAdministrationMethod AdministrationMethod,
    string? ProviderName, BenefitEnrollmentStatus Status, DateOnly CoverageStartDate, DateOnly? CoverageEndDate,
    string? ProviderReference, BenefitPremiumArrangement PremiumArrangement, decimal EmployeePremiumAmount,
    decimal EmployerPremiumAmount, BenefitEnrollmentDependentView[] Dependents, DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc, byte[] RowVersion, string Currency = "PHP", DateOnly? RenewalDue = null,
    bool DependentDetailsAvailable = true);

public sealed record BenefitEnrollmentHistoryView(Guid Id, string Action, BenefitEnrollmentStatus? FromStatus,
    BenefitEnrollmentStatus? ToStatus, string? Reason, string? Details, Guid? ActorUserId, DateTime OccurredAtUtc)
{
    public static BenefitEnrollmentHistoryView From(BenefitEnrollmentHistory x) =>
        new(x.Id, x.Action, x.FromStatus, x.ToStatus, x.Reason, x.Details, x.ActorUserId, x.OccurredAtUtc);
}

public sealed record BenefitEnrollmentFailure(Guid EmployeeId, string? EmployeeName, string Message);
public sealed record BenefitEnrollmentBulkResult(BenefitEnrollmentView[] Enrolled, BenefitEnrollmentFailure[] Failures);

public sealed class BenefitEnrollmentService(IBenefitCatalog catalog, IBenefitEligibilityStore eligibility,
    IBenefitEnrollmentStore store, IBenefitsAccess access, IBenefitsDirectory directory, TimeProvider clock,
    IBenefitRequestStore requests, IBenefitEntitlementStore transactions)
{
    internal async Task<BenefitEnrollmentView[]> ListOwnAsync(BenefitsActor actor, CancellationToken ct)
    {
        var rows = await store.EnrollmentsAsync(actor.CompanyId, actor.EmployeeId!.Value, null, ct);
        var views = await ToViewsAsync(actor.CompanyId, rows, ct, includeDependents: true);
        return views.Select(row => row with
        {
            Dependents = row.Dependents.Select(dependent => dependent with
            {
                DocumentReference = null, Notes = null, VerifiedByUserId = null
            }).ToArray()
        }).ToArray();
    }

    public async Task<BenefitEnrollmentView[]> ListAsync(Guid? employeeId, Guid? planId, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsRead, false);
        if (employeeId is Guid employee)
            _ = await directory.EmploymentAsync(actor.CompanyId, employee, ct) ?? throw new KeyNotFoundException();
        if (planId is Guid plan)
            _ = await catalog.PlanAsync(actor.CompanyId, plan, ct) ?? throw new KeyNotFoundException();
        var rows = await store.EnrollmentsAsync(actor.CompanyId, employeeId, planId, ct);
        return await ToViewsAsync(actor.CompanyId, rows, ct, actor.Sensitive);
    }

    public async Task<BenefitEnrollmentView> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsRead, false);
        var enrollment = await store.EnrollmentAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        return (await ToViewsAsync(actor.CompanyId, [enrollment], ct, actor.Sensitive))[0];
    }

    public async Task<BenefitEnrollmentHistoryView[]> HistoryAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsRead, false);
        _ = await store.EnrollmentAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        return (await store.HistoryAsync(actor.CompanyId, id, ct)).Select(BenefitEnrollmentHistoryView.From)
            .Select(row => actor.Sensitive ? row : row with { Reason = null, Details = null }).ToArray();
    }

    public async Task<BenefitDependent[]> DependentsAsync(Guid employeeId, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsRead, false);
        RequireDependentAccess(actor);
        var profile = await directory.ProfileAsync(actor.CompanyId, employeeId, ct) ?? throw new KeyNotFoundException();
        return profile.Dependents.OrderBy(x => x.FullName).ToArray();
    }

    public Task<BenefitEnrollmentView> CreateAsync(BenefitEnrollmentInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsManage, true);
        return transactions.InTransactionAsync(actor.CompanyId, async () =>
        {
            var enrollment = await BuildEnrollmentAsync(actor, input.PlanId, input.EmployeeId, input.CoverageStartDate,
                input.CoverageEndDate, input.ProviderReference, input.PremiumArrangement, input.EmployeePremiumAmount,
                input.EmployerPremiumAmount, input.Dependents ?? [], ct);
            await store.SaveAsync(ct);
            return (await ToViewsAsync(actor.CompanyId, [enrollment], ct, actor.Sensitive))[0];
        }, ct);
    }

    public Task<BenefitEnrollmentBulkResult> CreateBulkAsync(BenefitEnrollmentBulkInput input,
        CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsManage, true);
        return transactions.InTransactionAsync(actor.CompanyId, () => CreateBulkCoreAsync(actor, input, ct), ct);
    }

    private async Task<BenefitEnrollmentBulkResult> CreateBulkCoreAsync(BenefitsActor actor,
        BenefitEnrollmentBulkInput input, CancellationToken ct)
    {
        if (input.EmployeeIds is null || input.EmployeeIds.Length == 0)
            throw new ArgumentException("Select at least one employee to enroll.");
        var employments = (await directory.EmploymentsAsync(actor.CompanyId, ct)).ToDictionary(x => x.EmployeeId);
        var created = new List<BenefitEnrollment>();
        var failures = new List<BenefitEnrollmentFailure>();
        foreach (var employeeId in input.EmployeeIds.Distinct())
        {
            try
            {
                var enrollment = await BuildEnrollmentAsync(actor, input.PlanId, employeeId,
                    input.CoverageStartDate, input.CoverageEndDate, input.ProviderReference,
                    input.PremiumArrangement, input.EmployeePremiumAmount, input.EmployerPremiumAmount, [], ct);
                created.Add(enrollment);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException)
            {
                failures.Add(new(employeeId, employments.GetValueOrDefault(employeeId)?.FullName, ex.Message));
            }
        }
        if (created.Count > 0) await store.SaveAsync(ct);
        return new(created.Count == 0
            ? []
            : await ToViewsAsync(actor.CompanyId, created.ToArray(), ct, actor.Sensitive), failures.ToArray());
    }

    public Task<BenefitEnrollmentView> UpdateAsync(Guid id, BenefitEnrollmentUpdateInput input,
        CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsManage, true);
        return transactions.InTransactionAsync(actor.CompanyId, () => UpdateCoreAsync(actor, id, input, ct), ct);
    }

    private async Task<BenefitEnrollmentView> UpdateCoreAsync(BenefitsActor actor, Guid id,
        BenefitEnrollmentUpdateInput input, CancellationToken ct)
    {
        var enrollment = await store.EnrollmentAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        CheckVersion(enrollment.RowVersion, input.RowVersion);
        var employment = await directory.EmploymentAsync(actor.CompanyId, enrollment.EmployeeId, ct)
            ?? throw new KeyNotFoundException();
        var definition = enrollment.Definition();
        if (enrollment.Status != BenefitEnrollmentStatus.Pending && input.CoverageStartDate != enrollment.CoverageStartDate)
            throw new InvalidOperationException("Coverage start is fixed after activation.");
        if (employment.SeparationDate is DateOnly separation && !definition.AllowsContinuation &&
            (input.CoverageEndDate is null || input.CoverageEndDate > separation))
            throw new InvalidOperationException("This plan revision does not allow coverage beyond separation.");
        await RequireEligibleAsync(actor.CompanyId, enrollment.PlanId, definition, employment,
            input.CoverageStartDate, ct);
        var previous = $"Prior coverage {enrollment.CoverageStartDate:yyyy-MM-dd} to {enrollment.CoverageEndDate:yyyy-MM-dd}; " +
            $"premium terms {enrollment.PremiumArrangement}, employee {enrollment.EmployeePremiumAmount}, employer {enrollment.EmployerPremiumAmount}.";
        enrollment.UpdateDetails(input.CoverageStartDate, input.CoverageEndDate, input.ProviderReference,
            input.PremiumArrangement, input.EmployeePremiumAmount, input.EmployerPremiumAmount);
        await EnsureNoOverlapAsync(actor.CompanyId, enrollment.EmployeeId, enrollment.PlanId, definition, enrollment.Id,
            enrollment.CoverageStartDate, enrollment.CoverageEndDate, ct);
        AddHistory(enrollment, "Updated", enrollment.Status, enrollment.Status, null,
            previous, actor.UserId);
        await store.SaveAsync(ct);
        return (await ToViewsAsync(actor.CompanyId, [enrollment], ct, actor.Sensitive))[0];
    }

    public Task<BenefitEnrollmentView> TransitionAsync(Guid id, string action,
        BenefitEnrollmentActionInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsManage, true);
        return transactions.InTransactionAsync(actor.CompanyId, () => TransitionCoreAsync(actor, id, action, input, ct), ct);
    }

    private async Task<BenefitEnrollmentView> TransitionCoreAsync(BenefitsActor actor, Guid id, string action,
        BenefitEnrollmentActionInput input, CancellationToken ct)
    {
        var enrollment = await store.EnrollmentAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (input.OperationId is Guid key &&
            (await store.HistoryAsync(actor.CompanyId, id, ct)).Any(row => row.Id == key))
            return (await ToViewsAsync(actor.CompanyId, [enrollment], ct, actor.Sensitive))[0];
        CheckVersion(enrollment.RowVersion, input.RowVersion);
        var previous = enrollment.Status;
        var effectiveDate = input.EffectiveDate;
        string historyAction;
        switch (action.Trim().ToLowerInvariant())
        {
            case "activate":
                var employment = await directory.EmploymentAsync(actor.CompanyId, enrollment.EmployeeId, ct)
                    ?? throw new KeyNotFoundException();
                var definition = enrollment.Definition();
                var today = await directory.TodayAsync(actor.CompanyId, ct);
                var effective = today > enrollment.CoverageStartDate ? today : enrollment.CoverageStartDate;
                if (enrollment.CoverageEndDate < effective)
                    throw new InvalidOperationException("Coverage has already ended.");
                await RequireEligibleAsync(actor.CompanyId, enrollment.PlanId, definition, employment, effective, ct);
                if (definition.RequiresApproval &&
                    !(await requests.RequestsAsync(actor.CompanyId, enrollment.EmployeeId, BenefitRequestStatus.Approved, ct))
                    .Any(request => request.Kind == BenefitRequestKind.Enrollment &&
                        request.PlanRevisionId == enrollment.PlanRevisionId && request.OccurrenceDate == enrollment.CoverageStartDate))
                    throw new InvalidOperationException("Approve the matching enrollment request before activating coverage.");
                enrollment.Activate();
                historyAction = "Activated";
                break;
            case "suspend":
                enrollment.Suspend(input.Reason);
                historyAction = "Suspended";
                break;
            case "reactivate":
                enrollment.Reactivate();
                historyAction = "Reactivated";
                break;
            case "expire":
                effectiveDate ??= enrollment.CoverageEndDate ?? await directory.TodayAsync(actor.CompanyId, ct);
                enrollment.Expire(effectiveDate);
                historyAction = "Expired";
                break;
            case "terminate":
                effectiveDate ??= await directory.TodayAsync(actor.CompanyId, ct);
                enrollment.Terminate(input.Reason, effectiveDate);
                historyAction = "Terminated";
                break;
            case "cancel":
                enrollment.Cancel(input.Reason);
                historyAction = "Cancelled";
                break;
            default:
                throw new ArgumentException("Select a valid enrollment status action.");
        }
        var details = effectiveDate is DateOnly end
            ? $"Coverage effective end date {end:yyyy-MM-dd}."
            : null;
        store.Add(new BenefitEnrollmentHistory(actor.CompanyId, id, historyAction, previous, enrollment.Status,
            input.Reason, details, actor.UserId, clock.GetUtcNow(), input.OperationId));
        await store.SaveAsync(ct);
        return (await ToViewsAsync(actor.CompanyId, [enrollment], ct, actor.Sensitive))[0];
    }

    public Task<BenefitEnrollmentDependentView> AddDependentAsync(Guid enrollmentId,
        BenefitEnrollmentDependentInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsManage, true);
        RequireDependentAccess(actor);
        return transactions.InTransactionAsync(actor.CompanyId, () => AddDependentCoreAsync(actor, enrollmentId, input, ct), ct);
    }

    private async Task<BenefitEnrollmentDependentView> AddDependentCoreAsync(BenefitsActor actor, Guid enrollmentId,
        BenefitEnrollmentDependentInput input, CancellationToken ct)
    {
        var enrollment = await store.EnrollmentAsync(actor.CompanyId, enrollmentId, ct)
            ?? throw new KeyNotFoundException();
        if (enrollment.Status is not (BenefitEnrollmentStatus.Pending or BenefitEnrollmentStatus.Active))
            throw new InvalidOperationException("Dependents can only be added to pending or active enrollments.");
        var definition = enrollment.Definition();
        if (!definition.AllowsDependents)
            throw new InvalidOperationException("This plan does not allow dependent coverage.");
        var existing = await store.DependentsAsync(actor.CompanyId, [enrollment.Id], ct);
        if (definition.MaxDependents is int max && existing.Length >= max)
            throw new InvalidOperationException($"The plan dependent limit of {max} has been reached.");
        if (existing.Any(x => x.OrganizationDependentId == input.DependentId))
            throw new InvalidOperationException("This dependent is already covered under the enrollment.");
        var profile = await directory.ProfileAsync(actor.CompanyId, enrollment.EmployeeId, ct)
            ?? throw new KeyNotFoundException();
        var dependent = profile.Dependents.FirstOrDefault(x => x.Id == input.DependentId && x.IsDependent)
            ?? throw new ArgumentException("Select a dependent from the employee's Organization profile.");
        var created = new BenefitEnrollmentDependent(actor.CompanyId, enrollment.Id, dependent.Id,
            dependent.FullName, dependent.Relationship, dependent.DateOfBirth, dependent.SexCode,
            input.AdditionalPremiumAmount, input.DocumentReference);
        created.SetCoverage(enrollment, input.CoverageStartDate, input.CoverageEndDate, input.CoverageLimit);
        store.Add(created);
        AddHistory(enrollment, "DependentAdded", enrollment.Status, enrollment.Status, null,
            $"Dependent {dependent.FullName} added to coverage ({CoverageSummary(created, enrollment)}).", actor.UserId);
        await store.SaveAsync(ct);
        return BenefitEnrollmentDependentView.From(created, enrollment);
    }

    public Task<BenefitEnrollmentDependentView> UpdateDependentAsync(Guid enrollmentId, Guid dependentId,
        BenefitEnrollmentDependentUpdateInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EnrollmentsManage, true);
        RequireDependentAccess(actor);
        return transactions.InTransactionAsync(actor.CompanyId,
            () => UpdateDependentCoreAsync(actor, enrollmentId, dependentId, input, ct), ct);
    }

    private async Task<BenefitEnrollmentDependentView> UpdateDependentCoreAsync(BenefitsActor actor,
        Guid enrollmentId, Guid dependentId, BenefitEnrollmentDependentUpdateInput input, CancellationToken ct)
    {
        var enrollment = await store.EnrollmentAsync(actor.CompanyId, enrollmentId, ct)
            ?? throw new KeyNotFoundException();
        if (enrollment.Status is not (BenefitEnrollmentStatus.Pending or BenefitEnrollmentStatus.Active))
            throw new InvalidOperationException("Dependent coverage can only be updated while the enrollment is pending or active.");
        var dependent = await store.DependentAsync(actor.CompanyId, enrollmentId, dependentId, ct)
            ?? throw new KeyNotFoundException();
        CheckVersion(dependent.RowVersion, input.RowVersion);
        if (input.UpdateCoverage)
            dependent.SetCoverage(enrollment, input.CoverageStartDate, input.CoverageEndDate, input.CoverageLimit);
        dependent.UpdateVerification(input.AdditionalPremiumAmount, input.DocumentReference,
            input.VerificationStatus, input.Notes, actor.UserId, clock.GetUtcNow());
        AddHistory(enrollment, "DependentUpdated", enrollment.Status, enrollment.Status, null,
            $"Dependent {dependent.FullName} verification set to {dependent.VerificationStatus} ({CoverageSummary(dependent, enrollment)}).", actor.UserId);
        await store.SaveAsync(ct);
        return BenefitEnrollmentDependentView.From(dependent, enrollment);
    }

    private async Task<BenefitEnrollment> BuildEnrollmentAsync(BenefitsActor actor, Guid planId, Guid employeeId,
        DateOnly coverageStartDate, DateOnly? coverageEndDate, string? providerReference,
        BenefitPremiumArrangement premiumArrangement, decimal employeePremiumAmount, decimal employerPremiumAmount,
        BenefitEnrollmentDependentSelection[] selections, CancellationToken ct)
    {
        var profile = await directory.ProfileAsync(actor.CompanyId, employeeId, ct)
            ?? throw new ArgumentException("Select an employee from this company.");
        var plan = await catalog.PlanAsync(actor.CompanyId, planId, ct)
            ?? throw new ArgumentException("Select a published benefit plan from this company.");
        if (plan.Status != BenefitPlanStatus.Published || plan.PublishedRevision < 1)
            throw new InvalidOperationException("Only published benefit plans can be enrolled.");
        var revision = (await catalog.RevisionsAsync(actor.CompanyId, plan.Id, ct))
            .FirstOrDefault(x => x.Number == plan.PublishedRevision)
            ?? throw new InvalidOperationException("The published plan revision could not be found.");
        var definition = revision.Definition();
        await RequireEligibleAsync(actor.CompanyId, plan.Id, definition, profile.Employment, coverageStartDate, ct);
        await EnsureNoOverlapAsync(actor.CompanyId, employeeId, plan.Id, definition, null, coverageStartDate, coverageEndDate, ct);
        var enrollment = new BenefitEnrollment(actor.CompanyId, employeeId, plan.Id, revision.Id, revision.Number,
            plan.Code, revision.DefinitionJson, revision.CategoryName, revision.BenefitTypeName,
            revision.AdministrationMethod, revision.ProviderName, coverageStartDate, coverageEndDate,
            providerReference, premiumArrangement, employeePremiumAmount, employerPremiumAmount);
        if (selections.Length > 0)
        {
            RequireDependentAccess(actor);
            if (!definition.AllowsDependents)
                throw new ArgumentException("This plan does not allow dependent coverage.");
            if (definition.MaxDependents is int max && selections.Length > max)
                throw new ArgumentException($"This plan allows at most {max} dependent(s).");
            if (selections.Any(x => x.DependentId == Guid.Empty) ||
                selections.Select(x => x.DependentId).Distinct().Count() != selections.Length)
                throw new ArgumentException("Select unique dependents from the employee's Organization profile.");
            var dependents = profile.Dependents.ToDictionary(x => x.Id);
            var dependentCoverage = new List<BenefitEnrollmentDependent>();
            foreach (var selection in selections)
            {
                if (!dependents.TryGetValue(selection.DependentId, out var dependent) || !dependent.IsDependent)
                    throw new ArgumentException("Select dependents from the employee's Organization profile.");
                var created = new BenefitEnrollmentDependent(actor.CompanyId, enrollment.Id, dependent.Id,
                    dependent.FullName, dependent.Relationship, dependent.DateOfBirth, dependent.SexCode,
                    selection.AdditionalPremiumAmount, selection.DocumentReference);
                created.SetCoverage(enrollment, selection.CoverageStartDate, selection.CoverageEndDate, selection.CoverageLimit);
                dependentCoverage.Add(created);
            }
            foreach (var dependent in dependentCoverage) store.Add(dependent);
        }
        store.Add(enrollment);
        AddHistory(enrollment, "Enrolled", null, BenefitEnrollmentStatus.Pending, null,
            $"Enrolled in {definition.Name} revision {revision.Number} effective {coverageStartDate:yyyy-MM-dd}.",
            actor.UserId);
        return enrollment;
    }

    private async Task RequireEligibleAsync(Guid companyId, Guid planId, BenefitPlanDefinition definition,
        BenefitEmployment employment, DateOnly coverageStartDate, CancellationToken ct)
    {
        var exceptions = await eligibility.EligibilityExceptionsAsync(companyId, planId, ct);
        var result = BenefitEligibilityService.Evaluate(definition, employment, coverageStartDate, exceptions);
        if (!result.Eligible)
            throw new InvalidOperationException(result.Reasons.Length > 0
                ? "Employee is not eligible for this plan: " + string.Join(" ", result.Reasons)
                : "Employee is not eligible for this plan.");
        if (result.EarliestCoverageDate is DateOnly earliest && coverageStartDate < earliest)
            throw new InvalidOperationException(
                $"Coverage cannot start before the earliest eligible coverage date {earliest:yyyy-MM-dd}.");
    }

    private async Task EnsureNoOverlapAsync(Guid companyId, Guid employeeId, Guid planId,
        BenefitPlanDefinition definition, Guid? exceptId,
        DateOnly coverageStartDate, DateOnly? coverageEndDate, CancellationToken ct)
    {
        var existing = await store.EnrollmentsAsync(companyId, employeeId, null, ct);
        var start = coverageStartDate;
        var end = coverageEndDate ?? DateOnly.MaxValue;
        foreach (var item in existing.Where(x => x.Id != exceptId && x.Status != BenefitEnrollmentStatus.Cancelled))
        {
            var otherStart = item.CoverageStartDate;
            var otherEnd = item.CoverageEndDate ?? DateOnly.MaxValue;
            var otherPlan = item.Definition();
            var conflicts = item.PlanId == planId || otherPlan.CategoryId == definition.CategoryId &&
                (!otherPlan.AllowsConcurrentCoverage || !definition.AllowsConcurrentCoverage);
            if (conflicts && start <= otherEnd && otherStart <= end)
                throw new InvalidOperationException(
                    $"The employee already has {item.PlanCode} coverage from {otherStart:yyyy-MM-dd} to {(item.CoverageEndDate.HasValue ? item.CoverageEndDate.Value.ToString("yyyy-MM-dd") : "open")}.");
        }
    }

    private void AddHistory(BenefitEnrollment enrollment, string action, BenefitEnrollmentStatus? from,
        BenefitEnrollmentStatus? to, string? reason, string? details, Guid? actorUserId)
    {
        store.Add(new BenefitEnrollmentHistory(enrollment.CompanyId, enrollment.Id, action, from, to, reason,
            details, actorUserId, clock.GetUtcNow()));
    }

    private async Task<BenefitEnrollmentView[]> ToViewsAsync(Guid companyId, BenefitEnrollment[] enrollments,
        CancellationToken ct, bool includeDependents)
    {
        if (enrollments.Length == 0) return [];
        var employments = (await directory.EmploymentsAsync(companyId, ct)).ToDictionary(x => x.EmployeeId);
        var dependentRows = includeDependents
            ? await store.DependentsAsync(companyId, enrollments.Select(x => x.Id).ToArray(), ct) : [];
        var dependents = dependentRows
            .GroupBy(x => x.EnrollmentId).ToDictionary(x => x.Key, x => x.OrderBy(d => d.FullName).ToArray());
        return enrollments.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.EmployeeId).Select(item =>
        {
            var employment = employments.GetValueOrDefault(item.EmployeeId);
            var definition = item.Definition();
            return new BenefitEnrollmentView(item.Id, item.EmployeeId,
                employment?.FullName ?? "Unknown employee", employment?.EmployeeNumber ?? "",
                item.PlanId, item.PlanCode, definition.Name, item.PlanRevisionId, item.PlanRevisionNumber,
                item.CategoryName, item.BenefitTypeName, item.AdministrationMethod, item.ProviderName,
                item.Status, item.CoverageStartDate, item.CoverageEndDate, item.ProviderReference,
                item.PremiumArrangement, item.EmployeePremiumAmount, item.EmployerPremiumAmount,
                dependents.TryGetValue(item.Id, out var rows)
                    ? rows.Select(row => BenefitEnrollmentDependentView.From(row, item)).ToArray()
                    : [], item.CreatedAtUtc, item.UpdatedAtUtc, item.RowVersion, definition.Currency,
                BenefitCoverageReviewService.RenewalDue(item.CoverageStartDate, item.CoverageEndDate, definition.RenewalFrequency),
                includeDependents);
        }).ToArray();
    }

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    private static void RequireDependentAccess(BenefitsActor actor)
    {
        if (!actor.Sensitive) throw new UnauthorizedAccessException();
    }

    private static string CoverageSummary(BenefitEnrollmentDependent dependent, BenefitEnrollment enrollment)
    {
        var view = BenefitEnrollmentDependentView.From(dependent, enrollment);
        var start = view.CoverageStartDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "open";
        var end = view.CoverageEndDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "open";
        var limit = view.CoverageLimit is decimal value
            ? value.ToString("0.##", CultureInfo.InvariantCulture)
            : "plan limit";
        return $"coverage {start} to {end}, limit {limit}";
    }
}
