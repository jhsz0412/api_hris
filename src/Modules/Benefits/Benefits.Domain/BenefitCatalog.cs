using System.Text.Json;

namespace Benefits.Domain;

public enum BenefitPlanStatus { Draft = 1, Published, Inactive }
public enum BenefitAdministrationMethod
{
    EmployerAdministered = 1, ProviderAdministered, GovernmentStatutory, Reimbursement, CashAllowance,
    NonMonetary, MembershipTracking
}
public enum BenefitProviderKind { Hmo = 1, Insurance, Government, ThirdParty, Other }
public enum BenefitContributionType { None = 0, FixedAmount = 1, PercentageOfBasicSalary = 2, PercentageOfPremium = 3 }
public enum BenefitRenewalFrequency { None = 0, Monthly, Quarterly, Semiannual, Annual }

/// <summary>
/// Captures the commercial and coverage terms frozen into each published plan revision:
/// name, category/type/provider references, effective period, coverage amount or percentage,
/// employee and employer contribution rules, dependent coverage limits, approval requirement, and policy notes.
/// </summary>
public sealed record BenefitContributionRule(BenefitContributionType Type, decimal Value)
{
    public void Validate(string label)
    {
        if (!Enum.IsDefined(Type)) throw new ArgumentException($"Select a valid {label} contribution type.");
        if (Type == BenefitContributionType.None)
        {
            if (Value != 0) throw new ArgumentException($"{label} contribution must be zero when the type is none.");
            return;
        }
        if (Type == BenefitContributionType.FixedAmount)
        {
            if (!BenefitValidation.MoneyPositive(Value))
                throw new ArgumentException($"{label} contribution must be a positive amount with up to two decimal places.");
            return;
        }
        if (!BenefitValidation.Percentage(Value))
            throw new ArgumentException($"{label} contribution percentage must be greater than zero and at most 100 with up to two decimal places.");
    }
}

public sealed record BenefitRequestRules(int? SubmissionDeadlineDays = null, bool RequiresEvidence = false,
    bool RequiresEntitlement = false, bool RequiresCoverage = true);

public sealed record BenefitPlanDefinition(
    string Name,
    string? Description,
    Guid CategoryId,
    Guid BenefitTypeId,
    Guid? ProviderId,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    decimal CoverageAmount,
    decimal? CoveragePercentage,
    BenefitContributionRule EmployeeContribution,
    BenefitContributionRule EmployerContribution,
    bool AllowsDependents,
    int? MaxDependents,
    bool RequiresApproval,
    string? PolicyReference,
    string? Notes,
    BenefitEligibilityRules? Eligibility = null,
    BenefitRequestRules? RequestRules = null,
    string Currency = "PHP",
    BenefitRenewalFrequency RenewalFrequency = BenefitRenewalFrequency.None,
    bool AllowsContinuation = false,
    bool AllowsPerformanceReference = false,
    bool AllowsConcurrentCoverage = false,
    string[]? AllowedDependentRelationships = null)
{
    public void Validate(bool publishing, bool requiresCoverageAmount = true)
    {
        if (!BenefitValidation.Required(Name, 150))
            throw new ArgumentException("Provide a benefit plan name of up to 150 characters.");
        if (Description?.Length > 2000)
            throw new ArgumentException("Description must be at most 2000 characters.");
        if (CategoryId == Guid.Empty || BenefitTypeId == Guid.Empty)
            throw new ArgumentException("Select a benefit category and benefit type.");
        if (EffectiveFrom == default)
            throw new ArgumentException("Provide a plan effective date.");
        if (EffectiveTo.HasValue && EffectiveTo.Value < EffectiveFrom)
            throw new ArgumentException("Plan end date cannot be earlier than the effective date.");
        if (!BenefitValidation.Money(CoverageAmount))
            throw new ArgumentException("Coverage amount must be zero or a positive amount with up to two decimal places.");
        if (CoveragePercentage.HasValue && !BenefitValidation.Percentage(CoveragePercentage.Value))
            throw new ArgumentException("Coverage percentage must be greater than zero and at most 100 with up to two decimal places.");
        if (requiresCoverageAmount && CoverageAmount == 0 && !CoveragePercentage.HasValue)
            throw new ArgumentException("Provide a coverage amount or coverage percentage.");
        (EmployeeContribution ?? throw new ArgumentException("Employee contribution configuration is required.")).Validate("Employee");
        (EmployerContribution ?? throw new ArgumentException("Employer contribution configuration is required.")).Validate("Employer");
        if (!AllowsDependents && MaxDependents.HasValue)
            throw new ArgumentException("Remove the dependent limit when dependent coverage is not allowed.");
        if (AllowedDependentRelationships is { Length: > 0 } relationships &&
            (!AllowsDependents || relationships.Any(value => !BenefitValidation.Required(value, 100)) ||
                relationships.Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != relationships.Length))
            throw new ArgumentException("Provide unique dependent relationships only when dependent coverage is allowed.");
        if (MaxDependents is < 1 or > 20)
            throw new ArgumentException("Dependent limit must be between 1 and 20 when provided.");
        if (PolicyReference?.Length > 150)
            throw new ArgumentException("Policy reference must be at most 150 characters.");
        if (Notes?.Length > 2000)
            throw new ArgumentException("Notes must be at most 2000 characters.");
        Eligibility?.Validate();
        if (RequestRules?.SubmissionDeadlineDays is < 0 or > 3650)
            throw new ArgumentException("Benefit submission deadline must be between 0 and 3650 days.");
        if (Currency is not { Length: 3 } || Currency.Any(c => !char.IsAsciiLetterUpper(c)))
            throw new ArgumentException("Enter a three-letter uppercase currency code, such as PHP.");
        if (!Enum.IsDefined(RenewalFrequency)) throw new ArgumentException("Select a valid renewal frequency.");
        if (publishing && string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Provide a benefit plan name before publishing.");
    }
}

public static class BenefitValidation
{
    public static bool Required(string? value, int length) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= length;

    public static bool Money(decimal value) => value is >= 0 and <= 999_999_999.99m && decimal.Round(value, 2) == value;
    public static bool MoneyPositive(decimal value) => value is > 0 and <= 999_999_999.99m && decimal.Round(value, 2) == value;
    public static bool Percentage(decimal value) => value is > 0 and <= 100 && decimal.Round(value, 2) == value;

    public static string Code(string? value, string label)
    {
        if (!Required(value, 40) || value!.Trim().Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException($"Provide a {label} code of up to 40 letters, digits, or hyphens.");
        return value.Trim().ToUpperInvariant();
    }

    public static string? Optional(string? value, int length, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > length) throw new ArgumentException($"{label} must be at most {length} characters.");
        return trimmed;
    }

    public static Guid Company(Guid companyId)
    {
        if (companyId == Guid.Empty) throw new ArgumentException("A company is required.");
        return companyId;
    }
}

public sealed class BenefitCategory
{
    private BenefitCategory() { }

    public BenefitCategory(Guid companyId, string code, string name, string? description, int sortOrder, bool isActive = true)
    {
        CompanyId = BenefitValidation.Company(companyId);
        Code = BenefitValidation.Code(code, "benefit category");
        Update(name, description, sortOrder, isActive);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string? Description { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Update(string name, string? description, int sortOrder, bool isActive)
    {
        if (!BenefitValidation.Required(name, 100)) throw new ArgumentException("Provide a benefit category name of up to 100 characters.");
        if (sortOrder is < 0 or > 9999) throw new ArgumentException("Sort order must be between 0 and 9999.");
        Name = name.Trim();
        Description = BenefitValidation.Optional(description, 500, "Category description");
        SortOrder = sortOrder;
        IsActive = isActive;
    }
}

public sealed class BenefitType
{
    private BenefitType() { }

    public BenefitType(Guid companyId, string code, string name, BenefitAdministrationMethod administrationMethod,
        string? description, bool isActive = true)
    {
        CompanyId = BenefitValidation.Company(companyId);
        Code = BenefitValidation.Code(code, "benefit type");
        Update(name, administrationMethod, description, isActive);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public BenefitAdministrationMethod AdministrationMethod { get; private set; }
    public bool RequiresCoverageAmount => AdministrationMethod is not (BenefitAdministrationMethod.GovernmentStatutory
        or BenefitAdministrationMethod.NonMonetary or BenefitAdministrationMethod.MembershipTracking);
    public string? Description { get; private set; }
    public bool IsActive { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Update(string name, BenefitAdministrationMethod administrationMethod, string? description, bool isActive)
    {
        if (!BenefitValidation.Required(name, 100)) throw new ArgumentException("Provide a benefit type name of up to 100 characters.");
        if (!Enum.IsDefined(administrationMethod)) throw new ArgumentException("Select a valid administration method.");
        Name = name.Trim();
        AdministrationMethod = administrationMethod;
        Description = BenefitValidation.Optional(description, 500, "Type description");
        IsActive = isActive;
    }
}

public sealed class BenefitProvider
{
    private BenefitProvider() { }

    public BenefitProvider(Guid companyId, string code, string name, BenefitProviderKind kind, string? contactPerson,
        string? email, string? phone, string? address, string? notes, bool isActive = true)
    {
        CompanyId = BenefitValidation.Company(companyId);
        Code = BenefitValidation.Code(code, "provider");
        Update(name, kind, contactPerson, email, phone, address, notes, isActive);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public BenefitProviderKind Kind { get; private set; }
    public string? ContactPerson { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? Address { get; private set; }
    public string? Notes { get; private set; }
    public bool IsActive { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Update(string name, BenefitProviderKind kind, string? contactPerson, string? email, string? phone,
        string? address, string? notes, bool isActive)
    {
        if (!BenefitValidation.Required(name, 150)) throw new ArgumentException("Provide a provider name of up to 150 characters.");
        if (!Enum.IsDefined(kind)) throw new ArgumentException("Select a valid provider kind.");
        Name = name.Trim();
        Kind = kind;
        ContactPerson = BenefitValidation.Optional(contactPerson, 150, "Contact person");
        var normalizedEmail = BenefitValidation.Optional(email, 254, "Provider email");
        if (normalizedEmail is not null && (!normalizedEmail.Contains('@') || normalizedEmail.Any(char.IsWhiteSpace)))
            throw new ArgumentException("Provider email is not valid.");
        Email = normalizedEmail;
        Phone = BenefitValidation.Optional(phone, 30, "Provider phone");
        Address = BenefitValidation.Optional(address, 500, "Provider address");
        Notes = BenefitValidation.Optional(notes, 2000, "Provider notes");
        IsActive = isActive;
    }
}

public sealed class BenefitPlan
{
    private BenefitPlan() { }

    public BenefitPlan(Guid companyId, string code, BenefitPlanDefinition definition)
    {
        CompanyId = BenefitValidation.Company(companyId);
        Code = BenefitValidation.Code(code, "benefit plan");
        SaveDraft(definition);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Code { get; private set; } = "";
    public BenefitPlanStatus Status { get; private set; }
    public int PublishedRevision { get; private set; }
    public string DefinitionJson { get; private set; } = "";
    public byte[] RowVersion { get; private set; } = [];
    public BenefitPlanDefinition Definition() => JsonSerializer.Deserialize<BenefitPlanDefinition>(DefinitionJson)!;

    public void SaveDraft(BenefitPlanDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        definition.Validate(false, requiresCoverageAmount: false);
        DefinitionJson = JsonSerializer.Serialize(definition);
        Status = BenefitPlanStatus.Draft;
    }

    public BenefitPlanRevision Publish(BenefitCategory category, BenefitType type, BenefitProvider? provider, DateTimeOffset now)
    {
        if (Status != BenefitPlanStatus.Draft) throw new InvalidOperationException("Only a draft benefit plan can be published.");
        var definition = Definition();
        definition.Validate(true, type.RequiresCoverageAmount);
        if (category.CompanyId != CompanyId || type.CompanyId != CompanyId ||
            category.Id != definition.CategoryId || type.Id != definition.BenefitTypeId)
            throw new ArgumentException("Select a benefit category and benefit type from this company.");
        if (definition.ProviderId is Guid providerId)
        {
            if (provider is null || provider.CompanyId != CompanyId || provider.Id != providerId)
                throw new ArgumentException("Select a benefit provider from this company.");
        }
        else if (provider is not null)
        {
            throw new ArgumentException("The benefit plan does not reference a provider.");
        }
        Status = BenefitPlanStatus.Published;
        PublishedRevision++;
        return new(this, category, type, provider, now);
    }

    public void Deactivate()
    {
        if (Status == BenefitPlanStatus.Inactive) throw new InvalidOperationException("The benefit plan is already inactive.");
        Status = BenefitPlanStatus.Inactive;
    }
}

public sealed class BenefitPlanRevision
{
    private BenefitPlanRevision() { }

    internal BenefitPlanRevision(BenefitPlan plan, BenefitCategory category, BenefitType type, BenefitProvider? provider, DateTimeOffset now)
    {
        CompanyId = plan.CompanyId;
        PlanId = plan.Id;
        Number = plan.PublishedRevision;
        DefinitionJson = plan.DefinitionJson;
        CategoryName = category.Name;
        BenefitTypeName = type.Name;
        AdministrationMethod = type.AdministrationMethod;
        ProviderName = provider?.Name;
        PublishedAtUtc = now.UtcDateTime;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid PlanId { get; private set; }
    public int Number { get; private set; }
    public string DefinitionJson { get; private set; } = "";
    public string CategoryName { get; private set; } = "";
    public string BenefitTypeName { get; private set; } = "";
    public BenefitAdministrationMethod AdministrationMethod { get; private set; }
    public string? ProviderName { get; private set; }
    public DateTime PublishedAtUtc { get; private set; }
    public BenefitPlanDefinition Definition() => JsonSerializer.Deserialize<BenefitPlanDefinition>(DefinitionJson)!;
}
