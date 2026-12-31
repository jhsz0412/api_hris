namespace Leave.Domain;

public enum LeaveCreditMethod { Manual = 0, Monthly = 1, Annual = 2 }

public sealed record LeavePolicySettings(decimal? AnnualEntitlementDays = null, LeaveCreditMethod CreditMethod = LeaveCreditMethod.Manual,
    int MinimumTenureMonths = 0, string? JobClassification = null, bool AllowFullDay = true, bool AllowHalfDay = true,
    bool AllowHourly = false, int? MaximumAdvanceDays = null, decimal? MaximumCarryoverDays = null,
    int? CreditExpirationDays = null);

public sealed class LeaveType : ICompanyLeaveRecord
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsPaid { get; set; }
    public bool RequiresBalance { get; set; }
    public bool RequiresAttachment { get; set; }
    public int MinimumNoticeDays { get; set; }
    public decimal? MaximumDaysPerRequest { get; set; }
    public bool DefaultEligible { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public decimal? AnnualEntitlementDays { get; private set; }
    public LeaveCreditMethod CreditMethod { get; private set; }
    public int MinimumTenureMonths { get; private set; }
    public string? JobClassification { get; private set; }
    public bool AllowFullDay { get; private set; } = true;
    public bool AllowHalfDay { get; private set; } = true;
    public bool AllowHourly { get; private set; }
    public int? MaximumAdvanceDays { get; private set; }
    public decimal? MaximumCarryoverDays { get; private set; }
    public int? CreditExpirationDays { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<LeaveTypeEligibility> EmploymentTypeEligibilities { get; private set; } = [];

    public void Validate()
    {
        Code = Code?.Trim() ?? string.Empty;
        Name = Name?.Trim() ?? string.Empty;
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Leave type code and name are required.");
        if (Code.Length > 30) throw new ArgumentException("Leave type code must be at most 30 characters.");
        if (Name.Length > 100) throw new ArgumentException("Leave type name must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Leave type description must be at most 500 characters.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') || !char.IsLetterOrDigit(Code[0]))
            throw new ArgumentException("Leave type code may contain only letters, digits, hyphens, underscores or dots, and must start with a letter or digit.");
        if (MinimumNoticeDays is < 0 or > 365)
            throw new ArgumentException("Minimum notice days must be between 0 and 365.");
        if (MaximumDaysPerRequest is { } maximum)
        {
            if (maximum <= 0m || maximum > 366m || decimal.Round(maximum, 2) != maximum)
                throw new ArgumentException("Maximum days per request must be greater than zero, at most 366, and use at most two decimal places.");
        }
    }

    public bool IsEligibleFor(Guid employmentTypeId) =>
        EmploymentTypeEligibilities.FirstOrDefault(x => x.EmploymentTypeId == employmentTypeId)?.IsEligible ?? DefaultEligible;

    public bool IsEligibleFor(Guid employmentTypeId, string? classification, DateOnly? employmentStart, DateOnly date) =>
        IsEligibleFor(employmentTypeId) &&
        (JobClassification is null || string.Equals(JobClassification, classification, StringComparison.OrdinalIgnoreCase)) &&
        (MinimumTenureMonths == 0 || employmentStart.HasValue && employmentStart.Value.AddMonths(MinimumTenureMonths) <= date);

    public LeavePolicySettings Settings() => new(AnnualEntitlementDays, CreditMethod, MinimumTenureMonths,
        JobClassification, AllowFullDay, AllowHalfDay, AllowHourly, MaximumAdvanceDays, MaximumCarryoverDays,
        CreditExpirationDays);

    public void Configure(LeavePolicySettings settings)
    {
        AnnualEntitlementDays = settings.AnnualEntitlementDays;
        CreditMethod = settings.CreditMethod;
        MinimumTenureMonths = settings.MinimumTenureMonths;
        JobClassification = string.IsNullOrWhiteSpace(settings.JobClassification) ? null : settings.JobClassification.Trim();
        AllowFullDay = settings.AllowFullDay;
        AllowHalfDay = settings.AllowHalfDay;
        AllowHourly = settings.AllowHourly;
        MaximumAdvanceDays = settings.MaximumAdvanceDays;
        MaximumCarryoverDays = settings.MaximumCarryoverDays;
        CreditExpirationDays = settings.CreditExpirationDays;
    }

    public void ValidateSettings()
    {
        if (!Enum.IsDefined(CreditMethod) || MinimumTenureMonths is < 0 or > 600 || JobClassification is { Length: > 60 })
            throw new ArgumentException("Select a valid credit method, job classification and tenure of 0 to 600 months.");
        if (!AllowFullDay && !AllowHalfDay && !AllowHourly)
            throw new ArgumentException("Enable at least one leave portion.");
        if (MaximumAdvanceDays is int advance && (advance < MinimumNoticeDays || advance > 366))
            throw new ArgumentException("The maximum filing advance must cover the minimum notice and be at most 366 days.");
        if (AnnualEntitlementDays is decimal annual && (annual is <= 0 or > 366 || decimal.Round(annual, 2) != annual) ||
            MaximumCarryoverDays is decimal carry && (carry is <= 0 or > 366 || decimal.Round(carry, 2) != carry) ||
            CreditExpirationDays is < 1 or > 3660)
            throw new ArgumentException("Enter valid entitlement, carryover and expiration limits.");
        if (CreditMethod != LeaveCreditMethod.Manual && (!RequiresBalance || AnnualEntitlementDays is null) ||
            !RequiresBalance && (MaximumCarryoverDays.HasValue || CreditExpirationDays.HasValue))
            throw new ArgumentException("Automatic credits require an annual entitlement and a balance. Carryover and expiration require a balance.");
    }
}

public sealed class LeaveTypeEligibility : ICompanyLeaveRecord
{
    public Guid CompanyId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public Guid EmploymentTypeId { get; set; }
    public bool IsEligible { get; set; }
}
