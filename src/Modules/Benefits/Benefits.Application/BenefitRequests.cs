using Benefits.Domain;

namespace Benefits.Application;

public interface IBenefitRequestStore
{
    Task<BenefitRequest[]> RequestsAsync(Guid company, Guid? employee, BenefitRequestStatus? status, CancellationToken ct);
    Task<BenefitRequest?> RequestAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<bool> DuplicateAsync(BenefitRequest request, CancellationToken ct);
    Task<BenefitRequestEvent[]> EventsAsync(Guid company, Guid id, CancellationToken ct);
    Task<bool> EventExistsAsync(Guid company, Guid eventId, string? action, CancellationToken ct);
    void Add(BenefitRequest request);
    void Add(BenefitRequestEvent entry);
    Task SaveAsync(CancellationToken ct);
}

public interface IBenefitEvidence
{
    Task<BenefitEvidence[]> ListAsync(Guid employee, bool self, CancellationToken ct);
}

public sealed record BenefitEvidence(Guid DocumentId, Guid VersionId, string FileName);
public sealed record BenefitRequestInput(Guid EmployeeId, Guid PlanId, BenefitRequestKind Kind,
    DateOnly OccurrenceDate, Guid? EnrollmentId, Guid? DependentId, Guid? EntitlementId, decimal? Amount,
    string Reason, string? Remarks, string? ReceiptReference, Guid? DocumentId, Guid? DocumentVersionId,
    byte[]? RowVersion = null);
public sealed record BenefitSubmitInput(Guid SubmissionKey, byte[] RowVersion);
public sealed record BenefitDecisionInput(BenefitRequestStatus Status, decimal? Amount, string? Reason, byte[] RowVersion);
public sealed record BenefitSettlementInput(string Reference, byte[] RowVersion);
public sealed record BenefitRequestEventView(string Action, BenefitRequestStatus Status, DateTime OccurredAtUtc);
public sealed record BenefitRequestView(Guid Id, Guid EmployeeId, Guid PlanId, string PlanName, Guid? EnrollmentId,
    Guid? DependentId, Guid? EntitlementId, BenefitRequestKind Kind, BenefitRequestStatus Status,
    BenefitUtilizationStatus UtilizationStatus, BenefitSettlementStatus SettlementStatus, DateOnly OccurrenceDate,
    decimal? RequestedAmount, decimal? ApprovedAmount, string? Reason, string? Remarks, string? ReceiptReference,
    Guid? DocumentId, Guid? DocumentVersionId, bool RequiresApproval, Guid? ApprovalId,
    string? DecisionReason, string? SettlementReference, DateTime CreatedAtUtc, DateTime? SubmittedAtUtc,
    bool CancellationPending, byte[] RowVersion);

public sealed class BenefitRequestService(IBenefitRequestStore requests, IBenefitEntitlementStore ledgerStore,
    BenefitEntitlementService ledger, IBenefitEnrollmentStore enrollments, IBenefitCatalog catalog,
    IBenefitEligibilityStore eligibility, IBenefitsDirectory directory, IBenefitsAccess access,
    IBenefitEvidence evidence, BenefitApprovalProcessor approval, BenefitRequestResolution resolution, TimeProvider clock)
{
    public async Task<BenefitRequestView[]> ListAsync(Guid? employee, BenefitRequestStatus? status, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.RequestsRead, false);
        return (await requests.RequestsAsync(actor.CompanyId, employee, status, ct))
            .Select(row => View(row, actor.Sensitive)).ToArray();
    }

    public async Task<BenefitRequestView> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.RequestsRead, false);
        return View(await GetAsync(actor.CompanyId, id, false, ct), actor.Sensitive);
    }

    public async Task<BenefitRequestEventView[]> HistoryAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.RequestsRead, false);
        _ = await GetAsync(actor.CompanyId, id, false, ct);
        return (await requests.EventsAsync(actor.CompanyId, id, ct))
            .Select(x => new BenefitRequestEventView(x.Action, x.Status, x.OccurredAtUtc)).ToArray();
    }

    public async Task<BenefitEvidence[]> EvidenceAsync(Guid employee, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.RequestsManage, false);
        if (!actor.Sensitive) throw new UnauthorizedAccessException();
        _ = await directory.EmploymentAsync(actor.CompanyId, employee, ct) ?? throw new KeyNotFoundException();
        return await evidence.ListAsync(employee, false, ct);
    }

    public Task<BenefitRequestView> SaveDraftAsync(Guid id, BenefitRequestInput input, bool create, CancellationToken ct,
        bool self = false)
    {
        var actor = RequestActor(self);
        if (self)
        {
            if (input.EmployeeId != Guid.Empty && input.EmployeeId != actor.EmployeeId) throw new KeyNotFoundException();
            input = input with { EmployeeId = actor.EmployeeId!.Value };
        }
        return ledgerStore.InTransactionAsync(actor.CompanyId, async () =>
        {
            var request = await requests.RequestAsync(actor.CompanyId, id, true, ct);
            if (request is not null)
            {
                if (request.EmployeeId != input.EmployeeId) throw new KeyNotFoundException();
                if (self && request.CreatedByUserId != actor.UserId) throw new UnauthorizedAccessException();
                if (!self) RequireDetails(actor, request.Kind, request.DocumentId);
                if (create) return ViewForActor(request, actor, self);
                CheckVersion(request, input.RowVersion);
            }
            else
            {
                if (!create) throw new KeyNotFoundException();
                request = new(id, actor.CompanyId, input.EmployeeId, actor.UserId, clock.GetUtcNow());
                requests.Add(request);
            }
            if (!self) RequireDetails(actor, input.Kind, input.DocumentId);
            _ = await directory.EmploymentAsync(actor.CompanyId, input.EmployeeId, ct) ?? throw new KeyNotFoundException();
            var revision = await GetRevisionAsync(actor.CompanyId, input.EmployeeId, input.PlanId, input.EnrollmentId, ct);
            await ValidateEvidenceAsync(input.EmployeeId, input.DocumentId, input.DocumentVersionId, self, ct);
            request.Edit(revision, input.Kind, input.OccurrenceDate, input.EnrollmentId, input.DependentId,
                input.EntitlementId, input.Amount, input.Reason, input.Remarks, input.ReceiptReference,
                input.DocumentId, input.DocumentVersionId);
            await TrackAsync(request, create ? "Draft created" : "Draft updated", actor.UserId, ct);
            return ViewForActor(request, actor, self);
        }, ct);
    }

    public async Task<BenefitRequestView> SubmitAsync(Guid id, BenefitSubmitInput input, CancellationToken ct,
        bool self = false)
    {
        var actor = RequestActor(self);
        var request = await ledgerStore.InTransactionAsync(actor.CompanyId, async () =>
        {
            var row = await GetAsync(actor.CompanyId, id, true, ct);
            if (self)
            {
                RequireOwner(actor, row);
                if (row.CreatedByUserId != actor.UserId) throw new UnauthorizedAccessException();
            }
            else RequireDetails(actor, row.Kind, row.DocumentId);
            if (row.SubmissionKey == input.SubmissionKey) return row;
            CheckVersion(row, input.RowVersion);
            if (!row.Editable || input.SubmissionKey == Guid.Empty)
                throw new InvalidOperationException("Only an editable request with a submission key can be submitted.");
            if (await requests.EventExistsAsync(actor.CompanyId, input.SubmissionKey, null, ct))
                throw new InvalidOperationException("This submission key already belongs to another request cycle.");
            await ValidateSubmissionAsync(row, self, ct);
            if (await requests.DuplicateAsync(row, ct))
                throw new InvalidOperationException("A submitted request already uses this receipt or benefit occurrence.");
            Guid? reservation = null;
            if (row.EntitlementId is Guid entitlement && row.RequestedAmount is decimal amount)
            {
                reservation = (await ledger.ReserveAsync(actor, entitlement,
                    new(amount, row.Id.ToString(), null, LedgerKey(input.SubmissionKey, "reserve")),
                    ct)).Id;
            }
            row.Submit(input.SubmissionKey, actor.UserId, reservation, clock.GetUtcNow());
            requests.Add(new BenefitRequestEvent(row, "Submitted", actor.UserId, clock.GetUtcNow(), input.SubmissionKey));
            await requests.SaveAsync(ct);
            return row;
        }, ct);
        if (request.AwaitingApproval) await approval.ProcessAsync(actor.CompanyId, request.Id, ct);
        return ViewForActor(await GetAsync(actor.CompanyId, id, false, ct), actor, self);
    }

    public Task<BenefitRequestView> DecideAsync(Guid id, BenefitDecisionInput input, CancellationToken ct)
        => ChangeAsync(id, input, false, ct);

    public Task<BenefitRequestView> WithdrawOwnAsync(Guid id, byte[] version, string reason, CancellationToken ct)
        => ChangeAsync(id, new(BenefitRequestStatus.Withdrawn, null, reason, version), true, ct);

    private async Task<BenefitRequestView> ChangeAsync(Guid id, BenefitDecisionInput input, bool self, CancellationToken ct)
    {
        var actor = RequestActor(self);
        var request = await ledgerStore.InTransactionAsync(actor.CompanyId, async () =>
        {
            var row = await GetAsync(actor.CompanyId, id, true, ct);
            if (self) RequireOwner(actor, row);
            else RequireDetails(actor, row.Kind, row.DocumentId);
            CheckVersion(row, input.RowVersion);
            if (input.Status is BenefitRequestStatus.Approved or BenefitRequestStatus.Rejected)
            {
                if (row.RequiresApproval || row.Status != BenefitRequestStatus.Submitted || row.EmployeeId == actor.EmployeeId)
                    throw new InvalidOperationException("This decision requires the authorized approval workflow or another reviewer.");
                await resolution.ResolveAsync(row, input.Status, input.Amount, input.Reason, null, actor.UserId, ct);
            }
            else
            {
                row.RequestCancellation(input.Status, input.Reason ?? "");
                if (!row.AwaitingApproval)
                    await resolution.ResolveAsync(row, input.Status, null, row.DecisionReason, null, actor.UserId, ct);
                else
                    await TrackAsync(row, "Cancellation requested", actor.UserId, ct);
            }
            return row;
        }, ct);
        if (request.AwaitingApproval) await approval.ProcessAsync(actor.CompanyId, request.Id, ct);
        return ViewForActor(await GetAsync(actor.CompanyId, id, false, ct), actor, self);
    }

    public Task<BenefitRequestView> ReverseAsync(Guid id, BenefitDecisionInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.RequestsManage, true);
        return ledgerStore.InTransactionAsync(actor.CompanyId, async () =>
        {
            var row = await GetAsync(actor.CompanyId, id, true, ct);
            RequireDetails(actor, row.Kind, row.DocumentId);
            if (row.UtilizationStatus == BenefitUtilizationStatus.Reversed) return View(row, actor.Sensitive);
            CheckVersion(row, input.RowVersion);
            row.Reverse(input.Reason ?? "");
            await ledger.ReverseAsync(actor, row.EntitlementId!.Value, row.UtilizationId!.Value,
                new(row.ApprovedAmount!.Value, row.DecisionReason!, LedgerKey(row.SubmissionKey!.Value, "reverse")), ct);
            await TrackAsync(row, "Utilization reversed", actor.UserId, ct);
            return View(row, actor.Sensitive);
        }, ct);
    }

    public Task<BenefitRequestView> SettleAsync(Guid id, BenefitSettlementInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.SettlementManage, true);
        return ledgerStore.InTransactionAsync(actor.CompanyId, async () =>
        {
            var row = await GetAsync(actor.CompanyId, id, true, ct);
            if (row.SettlementStatus == BenefitSettlementStatus.Confirmed && row.SettlementReference == input.Reference?.Trim())
                return View(row, actor.Sensitive);
            CheckVersion(row, input.RowVersion);
            row.ConfirmSettlement(input.Reference);
            await TrackAsync(row, "Settlement confirmed", actor.UserId, ct);
            return View(row, actor.Sensitive);
        }, ct);
    }

    private async Task ValidateSubmissionAsync(BenefitRequest row, bool self, CancellationToken ct)
    {
        var company = row.CompanyId;
        var today = await directory.TodayAsync(company, ct);
        var employment = await directory.EmploymentAsync(company, row.EmployeeId, ct) ?? throw new KeyNotFoundException();
        var revisions = await catalog.RevisionsAsync(company, row.PlanId, ct);
        var revision = revisions.SingleOrDefault(x => x.Id == row.PlanRevisionId) ?? throw new KeyNotFoundException();
        var definition = revision.Definition();
        var rules = definition.RequestRules ?? new BenefitRequestRules();
        if (row.EnrollmentId is null)
        {
            var plan = await catalog.PlanAsync(company, row.PlanId, ct) ?? throw new KeyNotFoundException();
            if (plan.Status != BenefitPlanStatus.Published || plan.PublishedRevision != revision.Number)
                throw new InvalidOperationException("Update the draft to use the current published plan revision.");
        }
        if (row.OccurrenceDate < definition.EffectiveFrom ||
            definition.EffectiveTo is DateOnly end && row.OccurrenceDate > end)
            throw new ArgumentException("Benefit occurrence must be within the plan revision's effective dates.");
        var exceptions = await eligibility.EligibilityExceptionsAsync(company, row.PlanId, ct);
        var coverage = row.EnrollmentId is Guid id ? await enrollments.EnrollmentAsync(company, id, ct) : null;
        if (coverage is not null && (coverage.EmployeeId != row.EmployeeId || coverage.PlanRevisionId != row.PlanRevisionId))
            throw new KeyNotFoundException();
        var covered = coverage?.Status is (BenefitEnrollmentStatus.Active or BenefitEnrollmentStatus.Expired
            or BenefitEnrollmentStatus.Terminated) && coverage.CoverageStartDate <= row.OccurrenceDate &&
            (coverage.CoverageEndDate >= row.OccurrenceDate ||
                coverage.Status == BenefitEnrollmentStatus.Active && coverage.CoverageEndDate is null);
        if (!covered)
        {
            var result = BenefitEligibilityService.Evaluate(definition, employment, row.OccurrenceDate, exceptions);
            if (!result.Eligible || result.EarliestCoverageDate > row.OccurrenceDate)
                throw new InvalidOperationException("The employment is ineligible for this request on the occurrence date.");
        }
        if (row.Kind == BenefitRequestKind.Enrollment && (coverage is not null || row.DependentId.HasValue))
            throw new ArgumentException("An enrollment request must select a plan without existing coverage.");
        if (row.Kind == BenefitRequestKind.DependentCoverage)
        {
            var profile = await directory.ProfileAsync(company, row.EmployeeId, ct);
            if (!covered || !definition.AllowsDependents || profile is null ||
                !profile.Dependents.Any(x => x.Id == row.DependentId && x.IsDependent))
                throw new ArgumentException("Select an eligible dependent under existing coverage.");
        }
        else if (row.DependentId.HasValue)
            throw new ArgumentException("A dependent can only be linked to a dependent coverage request.");
        if (row.IsClaim)
        {
            if (!row.RequestedAmount.HasValue || row.OccurrenceDate > today)
                throw new ArgumentException("Claims require an amount or quantity and an occurrence on or before today.");
            if (rules.RequiresCoverage && !covered)
                throw new InvalidOperationException("This claim requires coverage on the occurrence date.");
            if (rules.SubmissionDeadlineDays is int deadline && today.DayNumber - row.OccurrenceDate.DayNumber > deadline)
                throw new InvalidOperationException("The submission deadline has passed.");
            if (row.Kind == BenefitRequestKind.Reimbursement &&
                (row.DocumentId is null || row.ReceiptReference is null))
                throw new ArgumentException("A reimbursement requires a receipt reference and supporting document.");
        }
        if (rules.RequiresEvidence && row.DocumentId is null)
            throw new ArgumentException("This plan requires supporting evidence.");
        if (rules.RequiresEntitlement && row.IsClaim && row.EntitlementId is null)
            throw new ArgumentException("This claim requires an entitlement.");
        if (definition.CoverageAmount > 0 && row.RequestedAmount > definition.CoverageAmount)
            throw new ArgumentException("The requested amount exceeds the plan limit.");
        if (row.EntitlementId is Guid entitlementId)
        {
            var entitlement = await ledgerStore.EntitlementAsync(company, entitlementId, ct) ?? throw new KeyNotFoundException();
            if (entitlement.EmployeeId != row.EmployeeId || entitlement.EnrollmentId != row.EnrollmentId)
                throw new KeyNotFoundException();
            if (!row.IsClaim || row.RequestedAmount is null || row.OccurrenceDate < entitlement.EffectiveFrom ||
                row.OccurrenceDate > entitlement.EffectiveTo)
                throw new InvalidOperationException("Select an entitlement covering the claim occurrence date.");
        }
        await ValidateEvidenceAsync(row.EmployeeId, row.DocumentId, row.DocumentVersionId, self, ct);
    }

    private async Task ValidateEvidenceAsync(Guid employee, Guid? document, Guid? version, bool self, CancellationToken ct)
    {
        if (document.HasValue && !(await evidence.ListAsync(employee, self, ct))
            .Any(x => x.DocumentId == document && x.VersionId == version))
            throw new KeyNotFoundException("Supporting document version is unavailable.");
    }

    private async Task<BenefitPlanRevision> GetRevisionAsync(Guid company,
        Guid employee, Guid planId, Guid? enrollmentId, CancellationToken ct)
    {
        var plan = await catalog.PlanAsync(company, planId, ct) ?? throw new KeyNotFoundException();
        var revisions = await catalog.RevisionsAsync(company, planId, ct);
        if (enrollmentId is not Guid id)
            return plan.Status == BenefitPlanStatus.Published
                ? revisions.SingleOrDefault(x => x.Number == plan.PublishedRevision) ?? throw new KeyNotFoundException()
                : throw new InvalidOperationException("Select a published benefit plan.");
        var enrollment = await enrollments.EnrollmentAsync(company, id, ct) ?? throw new KeyNotFoundException();
        if (enrollment.EmployeeId != employee || enrollment.PlanId != planId) throw new KeyNotFoundException();
        return revisions.Single(x => x.Id == enrollment.PlanRevisionId);
    }

    private async Task<BenefitRequest> GetAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        await requests.RequestAsync(company, id, track, ct) ?? throw new KeyNotFoundException();

    private async Task TrackAsync(BenefitRequest row, string action, Guid? actor, CancellationToken ct)
    {
        requests.Add(new BenefitRequestEvent(row, action, actor, clock.GetUtcNow()));
        await requests.SaveAsync(ct);
    }

    private static void RequireDetails(BenefitsActor actor, BenefitRequestKind kind, Guid? document)
    {
        if (!actor.Sensitive && (kind is BenefitRequestKind.Reimbursement or BenefitRequestKind.FinancialAssistance
            or BenefitRequestKind.DependentCoverage || document.HasValue))
            throw new UnauthorizedAccessException();
    }

    private BenefitsActor RequestActor(bool self) => self
        ? access.RequireOwn(BenefitsPermissions.SelfOwn, write: true)
        : access.Require(BenefitsPermissions.RequestsManage, true);

    private static void RequireOwner(BenefitsActor actor, BenefitRequest row)
    {
        if (row.EmployeeId != actor.EmployeeId) throw new KeyNotFoundException();
    }

    internal static BenefitRequestView ViewForActor(BenefitRequest row, BenefitsActor actor, bool self)
    {
        var view = View(row, self || actor.Sensitive);
        return self && row.CreatedByUserId != actor.UserId
            ? view with { Remarks = null, Reason = null, DocumentId = null, DocumentVersionId = null }
            : view;
    }

    private static void CheckVersion(BenefitRequest row, byte[]? version)
    {
        if (version is null || !row.RowVersion.SequenceEqual(version))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    internal static string LedgerKey(Guid cycle, string action) => $"claim:{cycle:N}:{action}";

    internal static BenefitRequestView View(BenefitRequest row, bool sensitive)
    {
        var details = sensitive || (!row.IsClaim && row.Kind != BenefitRequestKind.DependentCoverage && row.DocumentId is null);
        return new(row.Id, row.EmployeeId, details ? row.PlanId : Guid.Empty, details ? row.PlanName : "Confidential benefit",
            details ? row.EnrollmentId : null, details ? row.DependentId : null, details ? row.EntitlementId : null,
            row.Kind, row.Status, row.UtilizationStatus, row.SettlementStatus, row.OccurrenceDate, row.RequestedAmount,
            row.ApprovedAmount, details ? row.Reason : null, details ? row.Remarks : null,
            details ? row.ReceiptReference : null, details ? row.DocumentId : null, details ? row.DocumentVersionId : null,
            row.RequiresApproval, row.ApprovalId, details ? row.DecisionReason : null, row.SettlementReference,
            row.CreatedAtUtc, row.SubmittedAtUtc, row.CancellationTarget.HasValue, row.RowVersion);
    }
}

public sealed class BenefitRequestResolution(IBenefitRequestStore requests, BenefitEntitlementService ledger,
    IBenefitEntitlementStore entitlements, TimeProvider clock)
{
    internal async Task ResolveAsync(BenefitRequest request, BenefitRequestStatus status, decimal? amount, string? reason,
        Guid? outcome, Guid? user, CancellationToken ct)
    {
        var approved = status == BenefitRequestStatus.Approved ? amount ?? request.RequestedAmount : null;
        if (approved.HasValue && (!BenefitValidation.MoneyPositive(approved.Value) ||
            !request.RequestedAmount.HasValue || approved > request.RequestedAmount))
            throw new ArgumentException("Approved amount must be at most the requested amount.");
        if (status == BenefitRequestStatus.Approved && approved != request.RequestedAmount &&
            !BenefitValidation.Required(reason, 1000))
            throw new ArgumentException("Enter a reason for partial approval.");
        Guid? utilization = null;
        if (request.EntitlementId is Guid entitlement && request.ReservationId is Guid reservation)
        {
            var actor = new BenefitsActor(request.CompanyId, user ?? request.SubmittedByUserId!.Value, null);
            var source = request.Id.ToString();
            var cycle = request.SubmissionKey!.Value;
            if (approved is decimal value)
                utilization = (await ledger.UtilizeAsync(actor, entitlement, reservation,
                    new(value, source, null, BenefitRequestService.LedgerKey(cycle, "use")), ct)).Id;
            var release = request.RequestedAmount!.Value - (approved ?? 0m);
            if (release > 0)
                await ledger.ReleaseAsync(actor, entitlement, reservation,
                    new(release, source, null, BenefitRequestService.LedgerKey(cycle, "release")), ct);
        }
        var monetary = request.EntitlementId is not Guid entitlementId ||
            (await entitlements.EntitlementAsync(request.CompanyId, entitlementId, ct))?.Unit == BenefitEntitlementUnit.Currency;
        request.Resolve(status, approved, reason, utilization, outcome, monetary);
        requests.Add(new BenefitRequestEvent(request, status.ToString(), user, clock.GetUtcNow(), outcome));
        await requests.SaveAsync(ct);
    }
}
