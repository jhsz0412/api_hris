namespace Benefits.Domain;

public enum BenefitEntitlementUnit { Currency = 1, Quantity = 2 }
public enum BenefitEntitlementPeriodType
{
    Monthly = 1, Quarterly = 2, SemiAnnual = 3, Annual = 4, OneTime = 5
}
public enum BenefitEntitlementPeriodStatus { Open = 1, Closed = 2 }
public enum BenefitLedgerEntryType
{
    Grant = 1, Carryover = 2, Adjustment = 3, Reservation = 4, Utilization = 5, Release = 6, Reversal = 7,
    Expiration = 8
}

/// <summary>
/// Company-administered entitlement configuration linked to an enrollment. Period grants are materialized
/// deterministically from its calendar period type, effective dates, proration and carryover settings.
/// </summary>
public sealed class BenefitEntitlement
{
    private BenefitEntitlement() { }

    public BenefitEntitlement(Guid companyId, Guid enrollmentId, Guid employeeId, Guid planId, string code,
        string name, BenefitEntitlementUnit unit, BenefitEntitlementPeriodType periodType, decimal periodAmount,
        DateOnly effectiveFrom, DateOnly effectiveTo, bool prorateByDays, bool allowsCarryover,
        decimal maxCarryoverAmount, int? carryoverExpiryDays, string? notes)
    {
        CompanyId = BenefitValidation.Company(companyId);
        if (enrollmentId == Guid.Empty || employeeId == Guid.Empty || planId == Guid.Empty)
            throw new ArgumentException("An enrollment, employee and plan are required for a benefit entitlement.");
        EnrollmentId = enrollmentId;
        EmployeeId = employeeId;
        PlanId = planId;
        Code = BenefitValidation.Code(code, "entitlement");
        if (!Enum.IsDefined(unit)) throw new ArgumentException("Select a valid entitlement unit.");
        if (!Enum.IsDefined(periodType)) throw new ArgumentException("Select a valid entitlement period type.");
        if (!BenefitValidation.MoneyPositive(periodAmount))
            throw new ArgumentException("Period amount must be a positive amount with up to two decimal places.");
        if (effectiveFrom == default || effectiveTo == default)
            throw new ArgumentException("Provide the entitlement effective period.");
        if (effectiveTo < effectiveFrom)
            throw new ArgumentException("The entitlement end date cannot be earlier than its start date.");
        if (effectiveTo.Year == 9999 ||
            (effectiveFrom.Year <= 9989 && effectiveTo > effectiveFrom.AddYears(10)))
            throw new ArgumentException("An entitlement effective period cannot exceed 10 years.");
        if (!allowsCarryover)
        {
            if (maxCarryoverAmount != 0 || carryoverExpiryDays.HasValue)
                throw new ArgumentException("Set carryover amount and expiry days to zero or empty when carryover is disabled.");
        }
        else
        {
            if (!BenefitValidation.MoneyPositive(maxCarryoverAmount))
                throw new ArgumentException("Maximum carryover must be a positive amount with up to two decimal places.");
            if (carryoverExpiryDays is < 1 or > 366)
                throw new ArgumentException("Carryover expiry days must be between 1 and 366 when provided.");
        }
        Unit = unit;
        PeriodType = periodType;
        PeriodAmount = periodAmount;
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
        ProrateByDays = prorateByDays;
        AllowsCarryover = allowsCarryover;
        MaxCarryoverAmount = allowsCarryover ? maxCarryoverAmount : 0;
        CarryoverExpiryDays = allowsCarryover ? carryoverExpiryDays : null;
        Notes = BenefitValidation.Optional(notes, 1000, "Entitlement notes");
        IsActive = true;
        Name = NormalizeName(name);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EnrollmentId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid PlanId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public BenefitEntitlementUnit Unit { get; private set; }
    public BenefitEntitlementPeriodType PeriodType { get; private set; }
    public decimal PeriodAmount { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly EffectiveTo { get; private set; }
    public bool ProrateByDays { get; private set; }
    public bool AllowsCarryover { get; private set; }
    public decimal MaxCarryoverAmount { get; private set; }
    public int? CarryoverExpiryDays { get; private set; }
    public string? Notes { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Update(string name, string? notes, bool isActive)
    {
        Name = NormalizeName(name);
        Notes = BenefitValidation.Optional(notes, 1000, "Entitlement notes");
        IsActive = isActive;
    }

    private static string NormalizeName(string? value)
    {
        if (!BenefitValidation.Required(value, 150))
            throw new ArgumentException("Provide an entitlement name of up to 150 characters.");
        return value!.Trim();
    }
}

/// <summary>
/// A materialized entitlement period. Only the latest period remains open for new reservations and
/// adjustments; earlier periods are closed so carryover amounts remain stable.
/// </summary>
public sealed class BenefitEntitlementPeriod
{
    private BenefitEntitlementPeriod() { }

    public BenefitEntitlementPeriod(Guid companyId, Guid entitlementId, Guid enrollmentId, Guid employeeId,
        Guid planId, DateOnly periodStartDate, DateOnly periodEndDate, decimal periodAmount, decimal grantAmount)
    {
        CompanyId = BenefitValidation.Company(companyId);
        if (entitlementId == Guid.Empty || enrollmentId == Guid.Empty || employeeId == Guid.Empty ||
            planId == Guid.Empty)
            throw new ArgumentException("An entitlement period requires its entitlement and enrollment context.");
        if (periodStartDate == default || periodEndDate < periodStartDate)
            throw new ArgumentException("Provide a valid entitlement period date range.");
        if (!BenefitValidation.Money(periodAmount) || !BenefitValidation.Money(grantAmount))
            throw new ArgumentException("Entitlement period amounts must be zero or positive with up to two decimal places.");
        EntitlementId = entitlementId;
        EnrollmentId = enrollmentId;
        EmployeeId = employeeId;
        PlanId = planId;
        PeriodStartDate = periodStartDate;
        PeriodEndDate = periodEndDate;
        PeriodAmount = periodAmount;
        GrantAmount = grantAmount;
        Status = BenefitEntitlementPeriodStatus.Open;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EntitlementId { get; private set; }
    public Guid EnrollmentId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid PlanId { get; private set; }
    public DateOnly PeriodStartDate { get; private set; }
    public DateOnly PeriodEndDate { get; private set; }
    public decimal PeriodAmount { get; private set; }
    public decimal GrantAmount { get; private set; }
    public BenefitEntitlementPeriodStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }

    public void Close()
    {
        if (Status == BenefitEntitlementPeriodStatus.Closed)
            throw new InvalidOperationException("The entitlement period is already closed.");
        Status = BenefitEntitlementPeriodStatus.Closed;
    }
}

/// <summary>
/// Append-only ledger entry. Balance totals, reservations, utilization, releases, reversals and expirations
/// are derived from these rows and never stored as mutable balance columns.
/// </summary>
public sealed class BenefitLedgerEntry
{
    private BenefitLedgerEntry() { }

    public BenefitLedgerEntry(BenefitEntitlement entitlement, BenefitEntitlementPeriod period,
        BenefitLedgerEntryType entryType, decimal amount, string idempotencyKey, string? sourceReference,
        string? reason, Guid? relatedEntryId, DateOnly effectiveDate, DateOnly? expiresOn, Guid? actorUserId,
        DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(entitlement);
        ArgumentNullException.ThrowIfNull(period);
        if (period.EntitlementId != entitlement.Id || period.CompanyId != entitlement.CompanyId ||
            period.EnrollmentId != entitlement.EnrollmentId || period.EmployeeId != entitlement.EmployeeId ||
            period.PlanId != entitlement.PlanId)
            throw new ArgumentException("The ledger period does not belong to the entitlement.");
        if (!Enum.IsDefined(entryType)) throw new ArgumentException("Select a valid ledger entry type.");
        if (entryType == BenefitLedgerEntryType.Adjustment)
        {
            if (amount == 0 || !WithinRange(amount) || decimal.Round(amount, 2) != amount)
                throw new ArgumentException("Adjustment amounts must be non-zero with up to two decimal places.");
        }
        else if (!BenefitValidation.MoneyPositive(amount))
        {
            throw new ArgumentException("Ledger entry amounts must be positive with up to two decimal places.");
        }
        var key = idempotencyKey?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 100)
            throw new ArgumentException("Provide an idempotency key of up to 100 characters.");
        if (effectiveDate == default) throw new ArgumentException("Provide an effective date for the ledger entry.");
        var requiresRelated = entryType is BenefitLedgerEntryType.Utilization or BenefitLedgerEntryType.Release
            or BenefitLedgerEntryType.Reversal or BenefitLedgerEntryType.Expiration;
        if (requiresRelated && (relatedEntryId is null || relatedEntryId == Guid.Empty))
            throw new ArgumentException("This ledger entry must reference its related reservation, utilization or carryover entry.");
        if (!requiresRelated && relatedEntryId.HasValue)
            throw new ArgumentException("Only release, utilization, reversal and expiration entries can reference another entry.");
        var requiresExpiry = entryType == BenefitLedgerEntryType.Carryover;
        if (requiresExpiry && (!expiresOn.HasValue || expiresOn.Value <= effectiveDate))
            throw new ArgumentException("Carryover entries require an expiry date after their effective date.");
        if (!requiresExpiry && expiresOn.HasValue)
            throw new ArgumentException("Only carryover entries can record an expiry date.");
        var reasonText = BenefitValidation.Optional(reason, 1000, "Ledger reason");
        if (entryType is BenefitLedgerEntryType.Adjustment or BenefitLedgerEntryType.Reversal &&
            reasonText is null)
            throw new ArgumentException("A reason is required for adjustments and reversals.");
        CompanyId = entitlement.CompanyId;
        EntitlementId = entitlement.Id;
        PeriodId = period.Id;
        EnrollmentId = entitlement.EnrollmentId;
        EmployeeId = entitlement.EmployeeId;
        PlanId = entitlement.PlanId;
        EntryType = entryType;
        Amount = amount;
        IdempotencyKey = key;
        SourceReference = BenefitValidation.Optional(sourceReference, 200, "Source reference");
        Reason = reasonText;
        RelatedEntryId = relatedEntryId;
        EffectiveDate = effectiveDate;
        ExpiresOn = expiresOn;
        ActorUserId = actorUserId;
        OccurredAtUtc = occurredAt.UtcDateTime;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EntitlementId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid EnrollmentId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid PlanId { get; private set; }
    public BenefitLedgerEntryType EntryType { get; private set; }
    public decimal Amount { get; private set; }
    public string IdempotencyKey { get; private set; } = "";
    public string? SourceReference { get; private set; }
    public string? Reason { get; private set; }
    public Guid? RelatedEntryId { get; private set; }
    public DateOnly EffectiveDate { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    private static bool WithinRange(decimal value) => value is >= -999_999_999.99m and <= 999_999_999.99m;
}

public sealed record BenefitLedgerSummary(decimal Granted, decimal Carryover, decimal Adjustments,
    decimal Reserved, decimal Utilized, decimal Released, decimal Reversed, decimal Expired, decimal Available);

public static class BenefitLedgerMath
{
    public static decimal AvailableEffect(BenefitLedgerEntry entry) => entry.EntryType switch
    {
        BenefitLedgerEntryType.Grant or BenefitLedgerEntryType.Carryover or BenefitLedgerEntryType.Release
            or BenefitLedgerEntryType.Reversal => entry.Amount,
        BenefitLedgerEntryType.Adjustment => entry.Amount,
        BenefitLedgerEntryType.Reservation or BenefitLedgerEntryType.Expiration => -entry.Amount,
        _ => 0m,
    };

    public static BenefitLedgerSummary Summarize(IEnumerable<BenefitLedgerEntry> entries)
    {
        decimal granted = 0, carryover = 0, adjustments = 0, reservations = 0, utilizations = 0, releases = 0,
            reversals = 0, expirations = 0, available = 0;
        foreach (var entry in entries)
        {
            switch (entry.EntryType)
            {
                case BenefitLedgerEntryType.Grant: granted += entry.Amount; break;
                case BenefitLedgerEntryType.Carryover: carryover += entry.Amount; break;
                case BenefitLedgerEntryType.Adjustment: adjustments += entry.Amount; break;
                case BenefitLedgerEntryType.Reservation: reservations += entry.Amount; break;
                case BenefitLedgerEntryType.Utilization: utilizations += entry.Amount; break;
                case BenefitLedgerEntryType.Release: releases += entry.Amount; break;
                case BenefitLedgerEntryType.Reversal: reversals += entry.Amount; break;
                case BenefitLedgerEntryType.Expiration: expirations += entry.Amount; break;
            }
            available += AvailableEffect(entry);
        }
        return new(granted, carryover, adjustments, reservations - releases - utilizations,
            utilizations - reversals, releases, reversals, expirations, available);
    }

    public static decimal ReservationRemaining(Guid reservationId, IEnumerable<BenefitLedgerEntry> entries)
    {
        decimal remaining = 0;
        foreach (var entry in entries)
        {
            if (entry.EntryType == BenefitLedgerEntryType.Reservation && entry.Id == reservationId)
                remaining += entry.Amount;
            else if (entry.RelatedEntryId == reservationId &&
                     entry.EntryType is BenefitLedgerEntryType.Release or BenefitLedgerEntryType.Utilization)
                remaining -= entry.Amount;
        }
        return remaining;
    }

    public static decimal UtilizationRemaining(Guid utilizationId, IEnumerable<BenefitLedgerEntry> entries)
    {
        decimal remaining = 0;
        foreach (var entry in entries)
        {
            if (entry.EntryType == BenefitLedgerEntryType.Utilization && entry.Id == utilizationId)
                remaining += entry.Amount;
            else if (entry.RelatedEntryId == utilizationId && entry.EntryType == BenefitLedgerEntryType.Reversal)
                remaining -= entry.Amount;
        }
        return remaining;
    }
}

public static class BenefitEntitlementSchedule
{
    public static DateOnly PeriodStart(DateOnly date, BenefitEntitlementPeriodType type) => type switch
    {
        BenefitEntitlementPeriodType.Monthly => new DateOnly(date.Year, date.Month, 1),
        BenefitEntitlementPeriodType.Quarterly => new DateOnly(date.Year, ((date.Month - 1) / 3) * 3 + 1, 1),
        BenefitEntitlementPeriodType.SemiAnnual => new DateOnly(date.Year, date.Month <= 6 ? 1 : 7, 1),
        BenefitEntitlementPeriodType.Annual => new DateOnly(date.Year, 1, 1),
        BenefitEntitlementPeriodType.OneTime => date,
        _ => throw new ArgumentException("Select a valid entitlement period type."),
    };

    public static DateOnly PeriodEnd(DateOnly periodStart, BenefitEntitlementPeriodType type) => type switch
    {
        BenefitEntitlementPeriodType.Monthly => periodStart.AddMonths(1).AddDays(-1),
        BenefitEntitlementPeriodType.Quarterly => periodStart.AddMonths(3).AddDays(-1),
        BenefitEntitlementPeriodType.SemiAnnual => periodStart.AddMonths(6).AddDays(-1),
        BenefitEntitlementPeriodType.Annual => periodStart.AddYears(1).AddDays(-1),
        BenefitEntitlementPeriodType.OneTime => periodStart,
        _ => throw new ArgumentException("Select a valid entitlement period type."),
    };

    public static decimal ProratedAmount(decimal periodAmount, DateOnly periodStart, DateOnly fullPeriodEnd,
        DateOnly activeFrom, DateOnly activeTo)
    {
        if (fullPeriodEnd < periodStart) throw new ArgumentException("The period end cannot precede its start.");
        if (periodAmount < 0) throw new ArgumentException("The period amount cannot be negative.");
        var totalDays = fullPeriodEnd.DayNumber - periodStart.DayNumber + 1;
        var start = activeFrom > periodStart ? activeFrom : periodStart;
        var end = activeTo < fullPeriodEnd ? activeTo : fullPeriodEnd;
        if (end < start) return 0m;
        var activeDays = end.DayNumber - start.DayNumber + 1;
        if (activeDays >= totalDays) return periodAmount;
        return Math.Round(periodAmount * activeDays / totalDays, 2, MidpointRounding.AwayFromZero);
    }
}
