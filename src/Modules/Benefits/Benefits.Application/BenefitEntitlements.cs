using Benefits.Domain;

namespace Benefits.Application;

public interface IBenefitEntitlementStore
{
    Task<BenefitEntitlement[]> EntitlementsAsync(Guid companyId, Guid? enrollmentId, Guid? employeeId, Guid? planId,
        CancellationToken ct);
    Task<BenefitEntitlement?> EntitlementAsync(Guid companyId, Guid id, CancellationToken ct);
    Task<bool> EntitlementCodeExistsAsync(Guid companyId, string code, Guid? exceptId, CancellationToken ct);
    Task<BenefitEntitlementPeriod[]> PeriodsAsync(Guid companyId, Guid entitlementId, CancellationToken ct);
    Task<BenefitLedgerEntry[]> LedgerAsync(Guid companyId, Guid entitlementId, Guid? periodId, CancellationToken ct);
    Task<BenefitLedgerEntry?> LedgerEntryAsync(Guid companyId, Guid entitlementId, Guid entryId, CancellationToken ct);
    Task<BenefitLedgerEntry?> LedgerByIdempotencyKeyAsync(Guid companyId, string key, CancellationToken ct);
    void Add(BenefitEntitlement value);
    void Add(BenefitEntitlementPeriod value);
    void Add(BenefitLedgerEntry value);
    Task SaveAsync(CancellationToken ct);
    Task<T> InTransactionAsync<T>(Guid companyId, Func<Task<T>> action, CancellationToken ct);
}

public sealed record BenefitEntitlementInput(Guid EnrollmentId, string Code, string Name,
    BenefitEntitlementUnit Unit, BenefitEntitlementPeriodType PeriodType, decimal PeriodAmount,
    DateOnly EffectiveFrom, DateOnly EffectiveTo, bool ProrateByDays, bool AllowsCarryover,
    decimal MaxCarryoverAmount, int? CarryoverExpiryDays, string? Notes);
public sealed record BenefitEntitlementUpdateInput(string Name, string? Notes, bool IsActive, byte[]? RowVersion);
public sealed record BenefitPeriodEnsureInput(DateOnly? AsOfDate = null);
public sealed record BenefitAdjustmentInput(decimal Amount, string Reason, string IdempotencyKey,
    DateOnly? EffectiveDate = null);
public sealed record BenefitReservationInput(decimal Amount, string? SourceReference, string? Reason,
    string IdempotencyKey, DateOnly? EffectiveDate = null);
public sealed record BenefitReservationActionInput(decimal Amount, string? SourceReference, string? Reason,
    string IdempotencyKey, DateOnly? EffectiveDate = null);
public sealed record BenefitReversalInput(decimal Amount, string Reason, string IdempotencyKey,
    DateOnly? EffectiveDate = null);

public sealed record BenefitPeriodBalanceView(Guid Id, DateOnly PeriodStartDate, DateOnly PeriodEndDate,
    BenefitEntitlementPeriodStatus Status, decimal PeriodAmount, decimal GrantedAmount, decimal CarryoverAmount,
    DateOnly? CarryoverExpiresOn, decimal AdjustmentsAmount, decimal ReservedAmount, decimal UtilizedAmount,
    decimal ReleasedAmount, decimal ReversedAmount, decimal ExpiredAmount, decimal AvailableAmount);

public sealed record BenefitEntitlementView(Guid Id, Guid EnrollmentId, Guid EmployeeId, string EmployeeName,
    string EmployeeNumber, Guid PlanId, string PlanCode, string PlanName, string Code, string Name,
    BenefitEntitlementUnit Unit, BenefitEntitlementPeriodType PeriodType, decimal PeriodAmount,
    DateOnly EffectiveFrom, DateOnly EffectiveTo, bool ProrateByDays, bool AllowsCarryover,
    decimal MaxCarryoverAmount, int? CarryoverExpiryDays, string? Notes, bool IsActive,
    BenefitPeriodBalanceView[] Periods, decimal TotalAvailable, decimal TotalReserved, decimal TotalUtilized,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion, string Currency = "PHP",
    BenefitAdministrationMethod? AdministrationMethod = null);

public sealed record BenefitLedgerEntryView(Guid Id, Guid EntitlementId, Guid PeriodId, DateOnly PeriodStartDate,
    DateOnly PeriodEndDate, BenefitLedgerEntryType EntryType, decimal Amount, string IdempotencyKey,
    string? SourceReference, string? Reason, Guid? RelatedEntryId, DateOnly EffectiveDate, DateOnly? ExpiresOn,
    decimal? RemainingAmount, Guid? ActorUserId, DateTime OccurredAtUtc);

public sealed class BenefitEntitlementService(IBenefitEntitlementStore store, IBenefitEnrollmentStore enrollments,
    IBenefitCatalog catalog, IBenefitsAccess access, IBenefitsDirectory directory, TimeProvider clock)
{
    internal async Task<BenefitEntitlementView[]> ListOwnAsync(BenefitsActor actor, DateOnly today, CancellationToken ct)
    {
        var rows = await store.EntitlementsAsync(actor.CompanyId, null, actor.EmployeeId!.Value, null, ct);
        foreach (var row in rows) await MaterializePeriodsAsync(actor, row, today, ct);
        var views = await ToViewsAsync(actor.CompanyId, rows, ct);
        return views.Select(row => row with { Notes = null }).ToArray();
    }

    public async Task<BenefitEntitlementView[]> ListAsync(Guid? enrollmentId, Guid? employeeId, Guid? planId,
        CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EntitlementsRead, false);
        if (enrollmentId is Guid enrollmentKey)
            _ = await enrollments.EnrollmentAsync(actor.CompanyId, enrollmentKey, ct) ?? throw new KeyNotFoundException();
        if (employeeId is Guid employeeKey)
            _ = await directory.EmploymentAsync(actor.CompanyId, employeeKey, ct) ?? throw new KeyNotFoundException();
        if (planId is Guid planKey)
            _ = await catalog.PlanAsync(actor.CompanyId, planKey, ct) ?? throw new KeyNotFoundException();
        var rows = await store.EntitlementsAsync(actor.CompanyId, enrollmentId, employeeId, planId, ct);
        if (rows.Length == 0) return [];
        var today = await directory.TodayAsync(actor.CompanyId, ct);
        foreach (var row in rows)
            await MaterializePeriodsAsync(actor, row, today, ct);
        return await ToViewsAsync(actor.CompanyId, rows, ct);
    }

    public async Task<BenefitEntitlementView> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EntitlementsRead, false);
        var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        var today = await directory.TodayAsync(actor.CompanyId, ct);
        await MaterializePeriodsAsync(actor, entitlement, today, ct);
        return (await ToViewsAsync(actor.CompanyId, [entitlement], ct))[0];
    }

    public async Task<BenefitEntitlementView> CreateAsync(BenefitEntitlementInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EntitlementsManage, true);
        return await store.InTransactionAsync(actor.CompanyId, async () =>
        {
            var enrollment = await enrollments.EnrollmentAsync(actor.CompanyId, input.EnrollmentId, ct)
                ?? throw new KeyNotFoundException();
            if (enrollment.Status is not (BenefitEnrollmentStatus.Pending or BenefitEnrollmentStatus.Active
                or BenefitEnrollmentStatus.Suspended))
                throw new InvalidOperationException("Entitlements can only be configured for open enrollments.");
            if (enrollment.AdministrationMethod is not (BenefitAdministrationMethod.EmployerAdministered
                or BenefitAdministrationMethod.Reimbursement or BenefitAdministrationMethod.CashAllowance))
                throw new InvalidOperationException("Entitlement ledgers require a company-administered benefit.");
            if (input.EffectiveFrom == default || input.EffectiveTo == default)
                throw new ArgumentException("Provide the entitlement effective period.");
            if (input.EffectiveFrom < enrollment.CoverageStartDate)
                throw new ArgumentException(
                    $"Entitlement cannot start before the enrollment coverage start {enrollment.CoverageStartDate:yyyy-MM-dd}.");
            if (enrollment.CoverageEndDate is DateOnly coverageEnd && input.EffectiveTo > coverageEnd)
                throw new ArgumentException(
                    $"Entitlement cannot end after the enrollment coverage end {coverageEnd:yyyy-MM-dd}.");
            var definition = enrollment.Definition();
            if (input.EffectiveFrom < definition.EffectiveFrom)
                throw new ArgumentException(
                    $"Entitlement cannot start before the plan effective date {definition.EffectiveFrom:yyyy-MM-dd}.");
            if (definition.EffectiveTo is DateOnly planEnd && input.EffectiveTo > planEnd)
                throw new ArgumentException(
                    $"Entitlement cannot end after the plan end date {planEnd:yyyy-MM-dd}.");
            var entitlement = new BenefitEntitlement(actor.CompanyId, enrollment.Id, enrollment.EmployeeId,
                enrollment.PlanId, input.Code, input.Name, input.Unit, input.PeriodType, input.PeriodAmount,
                input.EffectiveFrom, input.EffectiveTo, input.ProrateByDays, input.AllowsCarryover,
                input.MaxCarryoverAmount, input.CarryoverExpiryDays, input.Notes);
            if (await store.EntitlementCodeExistsAsync(actor.CompanyId, entitlement.Code, null, ct))
                throw new InvalidOperationException("An entitlement with this code already exists in the company.");
            store.Add(entitlement);
            var today = await directory.TodayAsync(actor.CompanyId, ct);
            await EnsurePeriodsInternal(actor.CompanyId, entitlement, today, actor.UserId, ct);
            await store.SaveAsync(ct);
            return (await ToViewsAsync(actor.CompanyId, [entitlement], ct))[0];
        }, ct);
    }

    public async Task<BenefitEntitlementView> UpdateAsync(Guid id, BenefitEntitlementUpdateInput input,
        CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EntitlementsManage, true);
        var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        CheckVersion(entitlement.RowVersion, input.RowVersion);
        entitlement.Update(input.Name, input.Notes, input.IsActive);
        await store.SaveAsync(ct);
        return (await ToViewsAsync(actor.CompanyId, [entitlement], ct))[0];
    }

    public async Task<BenefitEntitlementView> EnsurePeriodsAsync(Guid id, BenefitPeriodEnsureInput? input,
        CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EntitlementsManage, true);
        if (input?.AsOfDate == DateOnly.MinValue)
            throw new ArgumentException("Provide a valid as-of date.");
        return await store.InTransactionAsync(actor.CompanyId, async () =>
        {
            var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            var asOf = input?.AsOfDate ?? await directory.TodayAsync(actor.CompanyId, ct);
            await EnsurePeriodsInternal(actor.CompanyId, entitlement, asOf, actor.UserId, ct);
            await store.SaveAsync(ct);
            return (await ToViewsAsync(actor.CompanyId, [entitlement], ct))[0];
        }, ct);
    }

    public async Task<BenefitLedgerEntryView[]> LedgerAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EntitlementsRead, false);
        var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        var today = await directory.TodayAsync(actor.CompanyId, ct);
        await MaterializePeriodsAsync(actor, entitlement, today, ct);
        var periods = (await store.PeriodsAsync(actor.CompanyId, entitlement.Id, ct)).ToDictionary(x => x.Id);
        var entries = await store.LedgerAsync(actor.CompanyId, entitlement.Id, null, ct);
        return entries.OrderBy(x => x.EffectiveDate).ThenBy(x => x.OccurredAtUtc).Select(entry =>
            ToEntryView(entry, periods[entry.PeriodId], entries)).ToArray();
    }

    public Task<BenefitLedgerEntryView> AdjustAsync(Guid id, BenefitAdjustmentInput input, CancellationToken ct)
    {
        var actor = access.Require(BenefitsPermissions.EntitlementsManage, true);
        var key = RequireKey(input.IdempotencyKey, false);
        return store.InTransactionAsync(actor.CompanyId, async () =>
        {
            var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            var existing = await ExistingEntryAsync(actor.CompanyId, entitlement, key,
                BenefitLedgerEntryType.Adjustment, ct);
            if (existing is not null) return await ExistingEntryViewAsync(actor.CompanyId, entitlement, existing, ct);
            var periods = await PrepareOpenPeriodAsync(actor.CompanyId, entitlement, actor.UserId, ct);
            var open = OpenPeriod(periods);
            var effectiveDate = ResolveEffectiveDate(input.EffectiveDate, open,
                await directory.TodayAsync(actor.CompanyId, ct));
            var entries = (await store.LedgerAsync(actor.CompanyId, entitlement.Id, open.Id, ct)).ToList();
            var summary = BenefitLedgerMath.Summarize(entries);
            if (summary.Available + input.Amount < 0)
                throw new InvalidOperationException("An adjustment cannot reduce the available balance below zero.");
            var entry = new BenefitLedgerEntry(entitlement, open, BenefitLedgerEntryType.Adjustment, input.Amount,
                key, null, input.Reason, null, effectiveDate, null, actor.UserId, clock.GetUtcNow());
            store.Add(entry);
            entries.Add(entry);
            await store.SaveAsync(ct);
            return ToEntryView(entry, open, entries);
        }, ct);
    }

    public Task<BenefitLedgerEntryView> ReserveAsync(Guid id, BenefitReservationInput input, CancellationToken ct) =>
        ReserveAsync(access.Require(BenefitsPermissions.EntitlementsManage, true), id, input, ct, false);

    internal Task<BenefitLedgerEntryView> ReserveAsync(BenefitsActor actor, Guid id, BenefitReservationInput input,
        CancellationToken ct, bool claim = true)
    {
        var key = RequireKey(input.IdempotencyKey, claim);
        return store.InTransactionAsync(actor.CompanyId, async () =>
        {
            var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            var existing = await ExistingEntryAsync(actor.CompanyId, entitlement, key,
                BenefitLedgerEntryType.Reservation, ct);
            if (existing is not null) return await ExistingEntryViewAsync(actor.CompanyId, entitlement, existing, ct);
            var periods = await PrepareOpenPeriodAsync(actor.CompanyId, entitlement, actor.UserId, ct);
            var open = OpenPeriod(periods);
            var effectiveDate = ResolveEffectiveDate(input.EffectiveDate, open,
                await directory.TodayAsync(actor.CompanyId, ct));
            var entries = (await store.LedgerAsync(actor.CompanyId, entitlement.Id, open.Id, ct)).ToList();
            var summary = BenefitLedgerMath.Summarize(entries);
            if (!BenefitValidation.MoneyPositive(input.Amount))
                throw new ArgumentException("Reservation amount must be positive with up to two decimal places.");
            if (summary.Available < input.Amount)
                throw new InvalidOperationException(
                    $"Insufficient available balance. Only {summary.Available:0.00} is available.");
            var entry = new BenefitLedgerEntry(entitlement, open, BenefitLedgerEntryType.Reservation, input.Amount,
                key, input.SourceReference, input.Reason, null, effectiveDate, null, actor.UserId, clock.GetUtcNow());
            store.Add(entry);
            entries.Add(entry);
            await store.SaveAsync(ct);
            return ToEntryView(entry, open, entries);
        }, ct);
    }

    public Task<BenefitLedgerEntryView> UtilizeAsync(Guid id, Guid reservationId,
        BenefitReservationActionInput input, CancellationToken ct) =>
        UtilizeAsync(access.Require(BenefitsPermissions.EntitlementsManage, true), id, reservationId, input, ct, false);

    internal Task<BenefitLedgerEntryView> UtilizeAsync(BenefitsActor actor, Guid id, Guid reservationId,
        BenefitReservationActionInput input, CancellationToken ct, bool claim = true)
    {
        var key = RequireKey(input.IdempotencyKey, claim);
        return store.InTransactionAsync(actor.CompanyId, async () =>
        {
            var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            var existing = await ExistingEntryAsync(actor.CompanyId, entitlement, key,
                BenefitLedgerEntryType.Utilization, ct);
            if (existing is not null)
            {
                if (existing.RelatedEntryId != reservationId)
                    throw new InvalidOperationException("This idempotency key was already used for another reservation.");
                return await ExistingEntryViewAsync(actor.CompanyId, entitlement, existing, ct);
            }
            var allEntries = (await store.LedgerAsync(actor.CompanyId, entitlement.Id, null, ct)).ToList();
            var reservation = allEntries.SingleOrDefault(x => x.Id == reservationId &&
                x.EntryType == BenefitLedgerEntryType.Reservation) ?? throw new KeyNotFoundException();
            RequireLedgerOwner(reservation, claim);
            var remaining = BenefitLedgerMath.ReservationRemaining(reservation.Id, allEntries);
            if (!BenefitValidation.MoneyPositive(input.Amount))
                throw new ArgumentException("Utilization amount must be positive with up to two decimal places.");
            if (input.Amount > remaining)
                throw new InvalidOperationException(
                    $"Utilization exceeds the remaining reservation amount of {remaining:0.00}.");
            var period = await PeriodForEntryAsync(actor.CompanyId, entitlement, reservation, ct);
            var effectiveDate = ResolveEffectiveDate(input.EffectiveDate, period,
                await directory.TodayAsync(actor.CompanyId, ct));
            var entry = new BenefitLedgerEntry(entitlement, period, BenefitLedgerEntryType.Utilization, input.Amount,
                key, input.SourceReference, input.Reason, reservation.Id, effectiveDate, null, actor.UserId,
                clock.GetUtcNow());
            store.Add(entry);
            allEntries.Add(entry);
            await store.SaveAsync(ct);
            return ToEntryView(entry, period, allEntries);
        }, ct);
    }

    public Task<BenefitLedgerEntryView> ReleaseAsync(Guid id, Guid reservationId,
        BenefitReservationActionInput input, CancellationToken ct) =>
        ReleaseAsync(access.Require(BenefitsPermissions.EntitlementsManage, true), id, reservationId, input, ct, false);

    internal Task<BenefitLedgerEntryView> ReleaseAsync(BenefitsActor actor, Guid id, Guid reservationId,
        BenefitReservationActionInput input, CancellationToken ct, bool claim = true)
    {
        var key = RequireKey(input.IdempotencyKey, claim);
        return store.InTransactionAsync(actor.CompanyId, async () =>
        {
            var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            var existing = await ExistingEntryAsync(actor.CompanyId, entitlement, key,
                BenefitLedgerEntryType.Release, ct);
            if (existing is not null)
            {
                if (existing.RelatedEntryId != reservationId)
                    throw new InvalidOperationException("This idempotency key was already used for another reservation.");
                return await ExistingEntryViewAsync(actor.CompanyId, entitlement, existing, ct);
            }
            var allEntries = (await store.LedgerAsync(actor.CompanyId, entitlement.Id, null, ct)).ToList();
            var reservation = allEntries.SingleOrDefault(x => x.Id == reservationId &&
                x.EntryType == BenefitLedgerEntryType.Reservation) ?? throw new KeyNotFoundException();
            RequireLedgerOwner(reservation, claim);
            var remaining = BenefitLedgerMath.ReservationRemaining(reservation.Id, allEntries);
            if (!BenefitValidation.MoneyPositive(input.Amount))
                throw new ArgumentException("Release amount must be positive with up to two decimal places.");
            if (input.Amount > remaining)
                throw new InvalidOperationException(
                    $"Release exceeds the remaining reservation amount of {remaining:0.00}.");
            var period = await PeriodForEntryAsync(actor.CompanyId, entitlement, reservation, ct);
            var effectiveDate = ResolveEffectiveDate(input.EffectiveDate, period,
                await directory.TodayAsync(actor.CompanyId, ct));
            var entry = new BenefitLedgerEntry(entitlement, period, BenefitLedgerEntryType.Release, input.Amount,
                key, input.SourceReference, input.Reason, reservation.Id, effectiveDate, null, actor.UserId,
                clock.GetUtcNow());
            store.Add(entry);
            allEntries.Add(entry);
            await store.SaveAsync(ct);
            return ToEntryView(entry, period, allEntries);
        }, ct);
    }

    public Task<BenefitLedgerEntryView> ReverseAsync(Guid id, Guid utilizationId, BenefitReversalInput input,
        CancellationToken ct) =>
        ReverseAsync(access.Require(BenefitsPermissions.EntitlementsManage, true), id, utilizationId, input, ct, false);

    internal Task<BenefitLedgerEntryView> ReverseAsync(BenefitsActor actor, Guid id, Guid utilizationId, BenefitReversalInput input,
        CancellationToken ct, bool claim = true)
    {
        var key = RequireKey(input.IdempotencyKey, claim);
        return store.InTransactionAsync(actor.CompanyId, async () =>
        {
            var entitlement = await store.EntitlementAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
            var existing = await ExistingEntryAsync(actor.CompanyId, entitlement, key,
                BenefitLedgerEntryType.Reversal, ct);
            if (existing is not null)
            {
                if (existing.RelatedEntryId != utilizationId)
                    throw new InvalidOperationException("This idempotency key was already used for another utilization.");
                return await ExistingEntryViewAsync(actor.CompanyId, entitlement, existing, ct);
            }
            var allEntries = (await store.LedgerAsync(actor.CompanyId, entitlement.Id, null, ct)).ToList();
            var utilization = allEntries.SingleOrDefault(x => x.Id == utilizationId &&
                x.EntryType == BenefitLedgerEntryType.Utilization) ?? throw new KeyNotFoundException();
            RequireLedgerOwner(utilization, claim);
            var remaining = BenefitLedgerMath.UtilizationRemaining(utilization.Id, allEntries);
            if (!BenefitValidation.MoneyPositive(input.Amount))
                throw new ArgumentException("Reversal amount must be positive with up to two decimal places.");
            if (input.Amount > remaining)
                throw new InvalidOperationException(
                    $"Reversal exceeds the reversible utilization amount of {remaining:0.00}.");
            var period = await PeriodForEntryAsync(actor.CompanyId, entitlement, utilization, ct);
            var effectiveDate = ResolveEffectiveDate(input.EffectiveDate, period,
                await directory.TodayAsync(actor.CompanyId, ct));
            var entry = new BenefitLedgerEntry(entitlement, period, BenefitLedgerEntryType.Reversal, input.Amount,
                key, null, input.Reason, utilization.Id, effectiveDate, null, actor.UserId,
                clock.GetUtcNow());
            store.Add(entry);
            allEntries.Add(entry);
            await store.SaveAsync(ct);
            return ToEntryView(entry, period, allEntries);
        }, ct);
    }

    private async Task<List<BenefitEntitlementPeriod>> PrepareOpenPeriodAsync(Guid companyId,
        BenefitEntitlement entitlement, Guid? actorUserId, CancellationToken ct)
    {
        var today = await directory.TodayAsync(companyId, ct);
        if (!entitlement.IsActive || today > entitlement.EffectiveTo)
            throw new InvalidOperationException("This entitlement is closed to new ledger activity.");
        await EnsurePeriodsInternal(companyId, entitlement, today, actorUserId, ct);
        await store.SaveAsync(ct);
        return (await store.PeriodsAsync(companyId, entitlement.Id, ct)).OrderBy(x => x.PeriodStartDate).ToList();
    }

    private Task<bool> MaterializePeriodsAsync(BenefitsActor actor, BenefitEntitlement entitlement, DateOnly today,
        CancellationToken ct) => store.InTransactionAsync(actor.CompanyId, async () =>
    {
        await EnsurePeriodsInternal(actor.CompanyId, entitlement, today, actor.UserId, ct);
        return true;
    }, ct);

    private static BenefitEntitlementPeriod OpenPeriod(List<BenefitEntitlementPeriod> periods)
    {
        var open = periods.LastOrDefault();
        if (open is null)
            throw new InvalidOperationException("No entitlement period is available.");
        if (open.Status != BenefitEntitlementPeriodStatus.Open)
            throw new InvalidOperationException("The entitlement has no open period for new ledger activity.");
        return open;
    }

    private async Task<BenefitEntitlementPeriod> PeriodForEntryAsync(Guid companyId, BenefitEntitlement entitlement,
        BenefitLedgerEntry entry, CancellationToken ct)
    {
        var periods = await store.PeriodsAsync(companyId, entitlement.Id, ct);
        return periods.SingleOrDefault(x => x.Id == entry.PeriodId) ?? throw new KeyNotFoundException();
    }

    private async Task EnsurePeriodsInternal(Guid companyId, BenefitEntitlement entitlement, DateOnly asOf,
        Guid? actorUserId, CancellationToken ct)
    {
        var periods = (await store.PeriodsAsync(companyId, entitlement.Id, ct))
            .OrderBy(x => x.PeriodStartDate).ToList();
        var target = asOf < entitlement.EffectiveFrom ? entitlement.EffectiveFrom
            : asOf > entitlement.EffectiveTo ? entitlement.EffectiveTo : asOf;
        var changed = false;
        while (periods.Count == 0 || periods[^1].PeriodEndDate < target)
        {
            if (periods.Count > 0 && (periods[^1].PeriodEndDate >= entitlement.EffectiveTo ||
                entitlement.PeriodType == BenefitEntitlementPeriodType.OneTime))
                break;
            DateOnly nextStart;
            if (periods.Count == 0)
                nextStart = entitlement.PeriodType == BenefitEntitlementPeriodType.OneTime
                    ? entitlement.EffectiveFrom
                    : BenefitEntitlementSchedule.PeriodStart(entitlement.EffectiveFrom, entitlement.PeriodType);
            else
                nextStart = periods[^1].PeriodEndDate.AddDays(1);
            if (nextStart > entitlement.EffectiveTo) break;
            var fullEnd = entitlement.PeriodType == BenefitEntitlementPeriodType.OneTime
                ? entitlement.EffectiveTo
                : BenefitEntitlementSchedule.PeriodEnd(nextStart, entitlement.PeriodType);
            var periodEnd = fullEnd > entitlement.EffectiveTo ? entitlement.EffectiveTo : fullEnd;
            decimal? carryover = null;
            if (periods.Count > 0)
            {
                var previous = periods[^1];
                var previousEntries = await ApplyExpirationsInternal(entitlement, previous, nextStart, actorUserId,
                    ct, () => changed = true);
                if (previous.Status == BenefitEntitlementPeriodStatus.Open)
                {
                    previous.Close();
                    changed = true;
                }
                var available = previousEntries.Sum(BenefitLedgerMath.AvailableEffect);
                if (entitlement.AllowsCarryover && available > 0)
                    carryover = Math.Min(available, entitlement.MaxCarryoverAmount);
            }
            var activeFrom = nextStart < entitlement.EffectiveFrom ? entitlement.EffectiveFrom : nextStart;
            var activeTo = periodEnd > entitlement.EffectiveTo ? entitlement.EffectiveTo : periodEnd;
            var grant = entitlement.ProrateByDays
                ? BenefitEntitlementSchedule.ProratedAmount(entitlement.PeriodAmount, nextStart, fullEnd, activeFrom,
                    activeTo)
                : entitlement.PeriodAmount;
            var period = new BenefitEntitlementPeriod(companyId, entitlement.Id, entitlement.EnrollmentId,
                entitlement.EmployeeId, entitlement.PlanId, nextStart, periodEnd, entitlement.PeriodAmount, grant);
            store.Add(period);
            periods.Add(period);
            if (grant > 0)
            {
                store.Add(new BenefitLedgerEntry(entitlement, period, BenefitLedgerEntryType.Grant, grant,
                    $"grant:{period.Id:N}", "Period grant", null, null, activeFrom, null, actorUserId,
                    clock.GetUtcNow()));
            }
            if (carryover is > 0m)
            {
                var defaultExpiry = periodEnd.AddDays(1);
                var expiresOn = entitlement.CarryoverExpiryDays is int days
                    ? new[] { nextStart.AddDays(days), defaultExpiry }.Min()
                    : defaultExpiry;
                store.Add(new BenefitLedgerEntry(entitlement, period, BenefitLedgerEntryType.Carryover,
                    carryover.Value, $"carry:{period.Id:N}", "Prior period carryover", null, null, nextStart,
                    expiresOn, actorUserId, clock.GetUtcNow()));
            }
            // Persist each materialized period before the next iteration reads ledger entries back.
            await store.SaveAsync(ct);
            changed = false;
            if (periodEnd >= target) break;
        }
        if (periods.Count > 0 && periods[^1].Status == BenefitEntitlementPeriodStatus.Open)
        {
            var last = periods[^1];
            var entries = await ApplyExpirationsInternal(entitlement, last, asOf, actorUserId, ct, () => changed = true);
            if (asOf > entitlement.EffectiveTo)
            {
                var available = entries.Sum(BenefitLedgerMath.AvailableEffect);
                var source = entries.FirstOrDefault(x => BenefitLedgerMath.AvailableEffect(x) > 0);
                for (var sequence = 0; available > 0 && source is not null; sequence++)
                {
                    var expired = Math.Min(available, 999_999_999.99m);
                    store.Add(new BenefitLedgerEntry(entitlement, last, BenefitLedgerEntryType.Expiration, expired,
                        $"end:{last.Id:N}:{sequence}", null, "Entitlement period ended.", source.Id,
                        entitlement.EffectiveTo.AddDays(1), null, actorUserId, clock.GetUtcNow()));
                    available -= expired;
                }
                last.Close();
                changed = true;
            }
        }
        if (changed) await store.SaveAsync(ct);
    }

    private async Task<List<BenefitLedgerEntry>> ApplyExpirationsInternal(BenefitEntitlement entitlement,
        BenefitEntitlementPeriod period, DateOnly cutoff, Guid? actorUserId, CancellationToken ct,
        Action changed)
    {
        var entries = (await store.LedgerAsync(entitlement.CompanyId, entitlement.Id, period.Id, ct)).ToList();
        foreach (var carryover in entries.Where(x => x.EntryType == BenefitLedgerEntryType.Carryover &&
                     x.ExpiresOn.HasValue).ToArray())
        {
            if (entries.Any(x => x.EntryType == BenefitLedgerEntryType.Expiration &&
                x.RelatedEntryId == carryover.Id))
                continue;
            var expiry = carryover.ExpiresOn!.Value;
            if (expiry > cutoff) continue;
            var availableBeforeExpiry = entries.Where(x => x.EffectiveDate < expiry)
                .Sum(BenefitLedgerMath.AvailableEffect);
            var totalAvailable = entries.Sum(BenefitLedgerMath.AvailableEffect);
            var amount = Math.Min(carryover.Amount, Math.Max(0m, Math.Min(availableBeforeExpiry, totalAvailable)));
            if (amount <= 0) continue;
            var expiration = new BenefitLedgerEntry(entitlement, period, BenefitLedgerEntryType.Expiration, amount,
                $"expire:{carryover.Id:N}", null, "Carryover expired.", carryover.Id, expiry, null, actorUserId,
                clock.GetUtcNow());
            store.Add(expiration);
            entries.Add(expiration);
            changed();
        }
        return entries;
    }

    private async Task<BenefitLedgerEntry?> ExistingEntryAsync(Guid companyId, BenefitEntitlement entitlement,
        string key, BenefitLedgerEntryType expectedType, CancellationToken ct)
    {
        var existing = await store.LedgerByIdempotencyKeyAsync(companyId, key, ct);
        if (existing is null) return null;
        if (existing.EntitlementId != entitlement.Id || existing.EntryType != expectedType)
            throw new InvalidOperationException("This idempotency key was already used for another ledger operation.");
        return existing;
    }

    private async Task<BenefitLedgerEntryView> ExistingEntryViewAsync(Guid companyId, BenefitEntitlement entitlement,
        BenefitLedgerEntry entry, CancellationToken ct)
    {
        var periods = (await store.PeriodsAsync(companyId, entitlement.Id, ct)).ToDictionary(x => x.Id);
        var entries = await store.LedgerAsync(companyId, entitlement.Id, entry.PeriodId, ct);
        return ToEntryView(entry, periods[entry.PeriodId], entries);
    }

    private static BenefitLedgerEntryView ToEntryView(BenefitLedgerEntry entry, BenefitEntitlementPeriod period,
        IEnumerable<BenefitLedgerEntry> periodEntries)
    {
        decimal? remaining = entry.EntryType switch
        {
            BenefitLedgerEntryType.Reservation => BenefitLedgerMath.ReservationRemaining(entry.Id, periodEntries),
            BenefitLedgerEntryType.Utilization => BenefitLedgerMath.UtilizationRemaining(entry.Id, periodEntries),
            _ => null,
        };
        return new(entry.Id, entry.EntitlementId, entry.PeriodId, period.PeriodStartDate, period.PeriodEndDate,
            entry.EntryType, entry.Amount, entry.IdempotencyKey, entry.SourceReference, entry.Reason,
            entry.RelatedEntryId, entry.EffectiveDate, entry.ExpiresOn, remaining, entry.ActorUserId,
            entry.OccurredAtUtc);
    }

    private async Task<BenefitEntitlementView[]> ToViewsAsync(Guid companyId, BenefitEntitlement[] entitlements,
        CancellationToken ct)
    {
        if (entitlements.Length == 0) return [];
        var enrollmentMap = (await enrollments.EnrollmentsAsync(companyId, null, null, ct)).ToDictionary(x => x.Id);
        var employments = (await directory.EmploymentsAsync(companyId, ct)).ToDictionary(x => x.EmployeeId);
        var list = new List<BenefitEntitlementView>(entitlements.Length);
        foreach (var entitlement in entitlements.OrderByDescending(x => x.CreatedAtUtc))
        {
            var periods = (await store.PeriodsAsync(companyId, entitlement.Id, ct))
                .OrderBy(x => x.PeriodStartDate).ToArray();
            var entries = await store.LedgerAsync(companyId, entitlement.Id, null, ct);
            var byPeriod = entries.GroupBy(x => x.PeriodId).ToDictionary(x => x.Key, x => x.ToArray());
            var periodViews = new List<BenefitPeriodBalanceView>(periods.Length);
            foreach (var period in periods)
            {
                var periodEntries = byPeriod.GetValueOrDefault(period.Id) ?? [];
                var summary = BenefitLedgerMath.Summarize(periodEntries);
                var carryoverEntry = periodEntries.FirstOrDefault(x => x.EntryType == BenefitLedgerEntryType.Carryover);
                periodViews.Add(new(period.Id, period.PeriodStartDate, period.PeriodEndDate, period.Status,
                    period.PeriodAmount, period.GrantAmount, summary.Carryover, carryoverEntry?.ExpiresOn,
                    summary.Adjustments, summary.Reserved, summary.Utilized, summary.Released, summary.Reversed,
                    summary.Expired, summary.Available));
            }
            var enrolled = enrollmentMap.GetValueOrDefault(entitlement.EnrollmentId);
            var employment = employments.GetValueOrDefault(entitlement.EmployeeId);
            var openEntries = entries.Where(x => periods.Any(period => period.Id == x.PeriodId &&
                period.Status == BenefitEntitlementPeriodStatus.Open)).ToArray();
            var openSummary = BenefitLedgerMath.Summarize(openEntries);
            list.Add(new(entitlement.Id, entitlement.EnrollmentId, entitlement.EmployeeId,
                employment?.FullName ?? "Unknown employee", employment?.EmployeeNumber ?? "",
                entitlement.PlanId, enrolled?.PlanCode ?? "", enrolled?.Definition().Name ?? "Unknown plan",
                entitlement.Code, entitlement.Name, entitlement.Unit, entitlement.PeriodType,
                entitlement.PeriodAmount, entitlement.EffectiveFrom, entitlement.EffectiveTo,
                entitlement.ProrateByDays, entitlement.AllowsCarryover, entitlement.MaxCarryoverAmount,
                entitlement.CarryoverExpiryDays, entitlement.Notes, entitlement.IsActive, periodViews.ToArray(),
                openSummary.Available, openSummary.Reserved, openSummary.Utilized, entitlement.CreatedAtUtc,
                entitlement.UpdatedAtUtc, entitlement.RowVersion, enrolled?.Definition().Currency ?? "PHP",
                enrolled?.AdministrationMethod));
        }
        return list.ToArray();
    }

    private static DateOnly ResolveEffectiveDate(DateOnly? requested, BenefitEntitlementPeriod period, DateOnly today)
    {
        if (requested is DateOnly date)
        {
            if (date == default) throw new ArgumentException("Provide a valid effective date.");
            if (date < period.PeriodStartDate || date > period.PeriodEndDate)
                throw new ArgumentException(
                    $"Effective date must fall within the entitlement period {period.PeriodStartDate:yyyy-MM-dd} to {period.PeriodEndDate:yyyy-MM-dd}.");
            return date;
        }
        if (today < period.PeriodStartDate) return period.PeriodStartDate;
        if (today > period.PeriodEndDate) return period.PeriodEndDate;
        return today;
    }

    private static string RequireKey(string? value, bool claim)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 100)
            throw new ArgumentException("Provide an idempotency key of up to 100 characters.");
        var key = value.Trim();
        if (!claim && key.StartsWith("claim:", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("This idempotency key is reserved for the claims workflow.");
        return key;
    }

    private static void RequireLedgerOwner(BenefitLedgerEntry entry, bool claim)
    {
        if (claim != entry.IdempotencyKey.StartsWith("claim:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("This ledger entry must be changed through its owning workflow.");
    }

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}
