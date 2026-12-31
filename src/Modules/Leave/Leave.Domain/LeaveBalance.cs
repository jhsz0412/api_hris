namespace Leave.Domain;

public sealed class LeavePeriod : ICompanyLeaveRecord
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LeaveTypeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Name = Name?.Trim() ?? string.Empty;
        if (LeaveTypeId == Guid.Empty) throw new ArgumentException("A leave type is required for a leave period.");
        if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("A leave period name is required.");
        if (Name.Length > 100) throw new ArgumentException("A leave period name must be at most 100 characters.");
        if (StartDate == default || EndDate == default) throw new ArgumentException("Leave period start and end dates are required.");
        if (EndDate < StartDate) throw new ArgumentException("The leave period end date cannot be before the start date.");
    }

    public bool Overlaps(DateOnly startDate, DateOnly endDate) => StartDate <= endDate && startDate <= EndDate;
}

public static class LeaveBalanceRules
{
    public const decimal MaximumDayMagnitude = 100000m;

    public static decimal ValidateDays(decimal days, bool allowNegative)
    {
        if (decimal.Round(days, 2) != days)
            throw new ArgumentException("Leave days must use at most two decimal places.");
        if (Math.Abs(days) > MaximumDayMagnitude)
            throw new ArgumentException("Leave days exceed the supported range.");
        if (days == 0m)
            throw new ArgumentException("Leave days must not be zero.");
        if (!allowNegative && days < 0m)
            throw new ArgumentException("Leave days must be greater than zero.");
        return days;
    }

    public static string ValidateReason(string? reason)
    {
        var value = reason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("A reason is required for a leave balance change.");
        if (value.Length > 500) throw new ArgumentException("The reason must be at most 500 characters.");
        return value;
    }

    public static string ValidateIdempotencyKey(string? idempotencyKey)
    {
        var value = idempotencyKey?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("An idempotency key is required.");
        if (value.Length > 100) throw new ArgumentException("The idempotency key must be at most 100 characters.");
        if (value.Any(char.IsControl)) throw new ArgumentException("The idempotency key contains invalid characters.");
        return value;
    }
}

public sealed class LeaveAccount : ICompanyLeaveRecord
{
    public Guid CompanyId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public Guid LeavePeriodId { get; set; }
    public decimal GrantedDays { get; private set; }
    public decimal AdjustedDays { get; private set; }
    public decimal ReservedDays { get; private set; }
    public decimal ConsumedDays { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    // Available is always derived so granted, adjusted, reserved and consumed changes stay reconcilable.
    public decimal AvailableDays => GrantedDays + AdjustedDays - ReservedDays - ConsumedDays;

    public static LeaveAccount Open(Guid companyId, Guid employeeId, Guid leaveTypeId, Guid leavePeriodId,
        decimal grantedDays)
    {
        if (companyId == Guid.Empty || employeeId == Guid.Empty || leaveTypeId == Guid.Empty || leavePeriodId == Guid.Empty)
            throw new ArgumentException("Company, employee, leave type and leave period are required.");
        var days = LeaveBalanceRules.ValidateDays(grantedDays, allowNegative: false);
        var account = new LeaveAccount
        {
            CompanyId = companyId,
            EmployeeId = employeeId,
            LeaveTypeId = leaveTypeId,
            LeavePeriodId = leavePeriodId
        };
        account.GrantedDays = days;
        return account;
    }

    public void Adjust(decimal days)
    {
        var change = LeaveBalanceRules.ValidateDays(days, allowNegative: true);
        var nextAdjusted = AdjustedDays + change;
        var nextAvailable = GrantedDays + nextAdjusted - ReservedDays - ConsumedDays;
        if (nextAvailable < 0m)
            throw new InvalidOperationException("The adjustment would make the available leave balance negative.");
        AdjustedDays = nextAdjusted;
    }

    public void EnsureNonNegative()
    {
        if (GrantedDays < 0m || ReservedDays < 0m || ConsumedDays < 0m || AvailableDays < 0m)
            throw new InvalidOperationException("Leave balance quantities cannot be negative.");
    }

    public LeaveLedgerEntry Reserve(Guid applicationId, Guid cycleKey, decimal days)
    {
        LeaveBalanceRules.ValidateDays(days, allowNegative: false);
        if (AvailableDays < days) throw new InvalidOperationException("The available leave balance is insufficient.");
        ReservedDays += days;
        return LeaveLedgerEntry.ForApplication(this, applicationId, cycleKey, LeaveLedgerEntryType.Reservation, days, 0m);
    }

    public LeaveLedgerEntry Settle(Guid applicationId, Guid cycleKey, decimal days, bool approved)
    {
        LeaveBalanceRules.ValidateDays(days, allowNegative: false);
        if (ReservedDays < days) throw new InvalidOperationException("The expected leave reservation is missing.");
        ReservedDays -= days;
        if (approved) ConsumedDays += days;
        return LeaveLedgerEntry.ForApplication(this, applicationId, cycleKey,
            approved ? LeaveLedgerEntryType.Consumption : LeaveLedgerEntryType.ReservationRelease, -days, approved ? days : 0m);
    }

    public LeaveLedgerEntry ReverseConsumption(Guid applicationId, Guid cycleKey, decimal days)
    {
        LeaveBalanceRules.ValidateDays(days, allowNegative: false);
        if (ConsumedDays < days) throw new InvalidOperationException("The original leave consumption is missing.");
        ConsumedDays -= days;
        return LeaveLedgerEntry.ForApplication(this, applicationId, cycleKey, LeaveLedgerEntryType.ConsumptionReversal, 0m, -days);
    }
}

public enum LeaveLedgerEntryType
{
    OpeningGrant = 1,
    Adjustment = 2,
    Reservation = 3,
    ReservationRelease = 4,
    Consumption = 5,
    ConsumptionReversal = 6,
    OvertimeCredit = 7,
    OvertimeReversal = 8,
    OvertimeExpiration = 9,
    OvertimeReconciliation = 10,
    Allocation = 11,
    Accrual = 12,
    CarryoverIn = 13,
    CarryoverOut = 14,
    Expiration = 15
}

public sealed class LeaveLedgerEntry : ICompanyLeaveRecord
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public Guid LeavePeriodId { get; set; }
    public LeaveLedgerEntryType EntryType { get; private set; }
    public decimal GrantedDelta { get; private set; }
    public decimal AdjustedDelta { get; private set; }
    public decimal ReservedDelta { get; private set; }
    public decimal ConsumedDelta { get; private set; }
    public string? Reason { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public Guid? ApplicationId { get; private set; }
    public Guid? SubmissionKey { get; private set; }
    public Guid? OvertimeSourceId { get; private set; }
    public Guid? OvertimePolicyId { get; private set; }
    public DateOnly? EffectiveDate { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public Guid? RelatedCreditId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }

    public static LeaveLedgerEntry OpeningGrant(Guid companyId, Guid employeeId, Guid leaveTypeId, Guid leavePeriodId,
        decimal days, string reason, string idempotencyKey, DateOnly? effective = null, DateOnly? expiresOn = null)
    {
        var amount = LeaveBalanceRules.ValidateDays(days, allowNegative: false);
        return new LeaveLedgerEntry
        {
            CompanyId = companyId,
            EmployeeId = employeeId,
            LeaveTypeId = leaveTypeId,
            LeavePeriodId = leavePeriodId,
            EntryType = LeaveLedgerEntryType.OpeningGrant,
            GrantedDelta = amount,
            EffectiveDate = effective, ExpiresOn = expiresOn,
            Reason = LeaveBalanceRules.ValidateReason(reason),
            IdempotencyKey = LeaveBalanceRules.ValidateIdempotencyKey(idempotencyKey)
        };
    }

    public static LeaveLedgerEntry ApplyCreditChange(LeaveAccount account, LeaveLedgerEntryType type, decimal days,
        DateOnly effective, DateOnly? expiresOn, string reason, string key, Guid? relatedCredit = null)
    {
        if (type switch
        {
            LeaveLedgerEntryType.Allocation or LeaveLedgerEntryType.Accrual or LeaveLedgerEntryType.CarryoverIn => days <= 0,
            LeaveLedgerEntryType.CarryoverOut => days >= 0,
            LeaveLedgerEntryType.Expiration => days >= 0 || relatedCredit is null,
            _ => true
        }) throw new ArgumentException("Invalid credit change.");
        var entry = Adjustment(account.CompanyId, account.EmployeeId, account.LeaveTypeId, account.LeavePeriodId, days, reason, key);
        account.Adjust(days);
        entry.EntryType = type;
        entry.EffectiveDate = effective;
        entry.ExpiresOn = expiresOn;
        entry.RelatedCreditId = relatedCredit;
        return entry;
    }

    public static LeaveLedgerEntry Adjustment(Guid companyId, Guid employeeId, Guid leaveTypeId, Guid leavePeriodId,
        decimal days, string reason, string idempotencyKey, DateOnly? effective = null, DateOnly? expiresOn = null)
    {
        var amount = LeaveBalanceRules.ValidateDays(days, allowNegative: true);
        return new LeaveLedgerEntry
        {
            CompanyId = companyId,
            EmployeeId = employeeId,
            LeaveTypeId = leaveTypeId,
            LeavePeriodId = leavePeriodId,
            EntryType = LeaveLedgerEntryType.Adjustment,
            AdjustedDelta = amount,
            EffectiveDate = effective, ExpiresOn = expiresOn,
            Reason = LeaveBalanceRules.ValidateReason(reason),
            IdempotencyKey = LeaveBalanceRules.ValidateIdempotencyKey(idempotencyKey)
        };
    }

    public static LeaveLedgerEntry ForOvertime(LeaveAccount account, Guid source, Guid policy, decimal days,
        DateOnly effective, DateOnly expiry, LeaveLedgerEntryType type, string reason, string key)
    {
        if (source == Guid.Empty || policy == Guid.Empty || expiry < effective || (type switch
            {
                LeaveLedgerEntryType.OvertimeCredit => days <= 0,
                LeaveLedgerEntryType.OvertimeReversal or LeaveLedgerEntryType.OvertimeExpiration => days >= 0,
                LeaveLedgerEntryType.OvertimeReconciliation => days > 0,
                _ => true
            })) throw new ArgumentException("Invalid overtime adjustment.");
        if (days != 0) account.Adjust(days);
        return new LeaveLedgerEntry
        {
            CompanyId = account.CompanyId, EmployeeId = account.EmployeeId, LeaveTypeId = account.LeaveTypeId,
            LeavePeriodId = account.LeavePeriodId, EntryType = type, AdjustedDelta = days,
            OvertimeSourceId = source, OvertimePolicyId = policy, EffectiveDate = effective, ExpiresOn = expiry,
            Reason = LeaveBalanceRules.ValidateReason(reason), IdempotencyKey = LeaveBalanceRules.ValidateIdempotencyKey(key)
        };
    }

    internal static LeaveLedgerEntry ForApplication(LeaveAccount account, Guid applicationId, Guid cycleKey,
        LeaveLedgerEntryType type, decimal reservedDelta, decimal consumedDelta) => new()
    {
        CompanyId = account.CompanyId, EmployeeId = account.EmployeeId, LeaveTypeId = account.LeaveTypeId,
        LeavePeriodId = account.LeavePeriodId, ApplicationId = applicationId, SubmissionKey = cycleKey,
        EntryType = type, ReservedDelta = reservedDelta, ConsumedDelta = consumedDelta
    };
}
