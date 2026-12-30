namespace Benefits.Domain;

public enum BenefitExceptionType { Allow = 1, Deny = 2 }
public enum BenefitStatutoryProgram { Sss = 1, PhilHealth = 2, PagIbig = 3, Ecc = 4 }
public enum BenefitVerificationStatus { Unverified = 1, Pending = 2, Verified = 3, NeedsCorrection = 4 }

/// <summary>
/// Configurable plan eligibility criteria. Empty reference lists mean "any". Waiting periods are
/// deterministic calendar days applied after the latest eligibility date.
/// </summary>
public sealed record BenefitEligibilityRules(
    Guid[]? DepartmentIds = null,
    Guid[]? PositionIds = null,
    Guid[]? EmploymentTypeIds = null,
    Guid[]? EmploymentStatusIds = null,
    int MinimumTenureDays = 0,
    bool RequiresRegularization = false,
    int WaitingPeriodDays = 0)
{
    public Guid[] Departments() => Normalize(DepartmentIds);
    public Guid[] Positions() => Normalize(PositionIds);
    public Guid[] EmploymentTypes() => Normalize(EmploymentTypeIds);
    public Guid[] EmploymentStatuses() => Normalize(EmploymentStatusIds);

    public void Validate()
    {
        if (MinimumTenureDays is < 0 or > 36500)
            throw new ArgumentException("Minimum tenure must be between 0 and 36500 days.");
        if (WaitingPeriodDays is < 0 or > 365)
            throw new ArgumentException("Waiting period must be between 0 and 365 days.");
        foreach (var list in new[] { DepartmentIds, PositionIds, EmploymentTypeIds, EmploymentStatusIds })
        {
            if (list is null) continue;
            if (list.Any(x => x == Guid.Empty) || list.Distinct().Count() != list.Length)
                throw new ArgumentException("Eligibility references must be unique and valid.");
        }
    }

    private static Guid[] Normalize(Guid[]? values) => values is { Length: > 0 } ? values.Distinct().ToArray() : [];
}

public sealed class BenefitEligibilityException
{
    private BenefitEligibilityException() { }

    public BenefitEligibilityException(Guid companyId, Guid planId, Guid employeeId, BenefitExceptionType exceptionType,
        DateOnly effectiveFrom, DateOnly? effectiveTo, string reason, bool isActive = true)
    {
        CompanyId = BenefitValidation.Company(companyId);
        if (planId == Guid.Empty || employeeId == Guid.Empty)
            throw new ArgumentException("A plan and employee are required for an eligibility exception.");
        PlanId = planId;
        EmployeeId = employeeId;
        Update(exceptionType, effectiveFrom, effectiveTo, reason, isActive);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid PlanId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public BenefitExceptionType ExceptionType { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public string Reason { get; private set; } = "";
    public bool IsActive { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Update(BenefitExceptionType exceptionType, DateOnly effectiveFrom, DateOnly? effectiveTo, string reason,
        bool isActive)
    {
        if (!Enum.IsDefined(exceptionType)) throw new ArgumentException("Select a valid exception type.");
        if (effectiveFrom == default) throw new ArgumentException("Provide an exception effective date.");
        if (effectiveTo.HasValue && effectiveTo.Value < effectiveFrom)
            throw new ArgumentException("Exception end date cannot be earlier than its effective date.");
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required for an eligibility exception.");
        var trimmed = reason.Trim();
        if (trimmed.Length > 1000) throw new ArgumentException("Exception reason must be at most 1000 characters.");
        ExceptionType = exceptionType;
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
        Reason = trimmed;
        IsActive = isActive;
    }

    public bool AppliesOn(DateOnly date) => IsActive && EffectiveFrom <= date &&
        (!EffectiveTo.HasValue || EffectiveTo.Value >= date);
}

/// <summary>
/// Tracks verification metadata for statutory memberships. The government identification number itself
/// remains owned by Organization.EmployeeGovernmentIdentification; Benefits stores only a reference and
/// verification/coverage metadata. No contribution rates or amounts are stored or calculated.
/// </summary>
public sealed class BenefitStatutoryMembership
{
    private BenefitStatutoryMembership() { }

    public BenefitStatutoryMembership(Guid companyId, Guid employeeId, BenefitStatutoryProgram program,
        Guid? governmentIdentificationId = null)
    {
        CompanyId = BenefitValidation.Company(companyId);
        if (employeeId == Guid.Empty) throw new ArgumentException("An employee is required for a statutory membership.");
        ValidateProgram(program);
        EmployeeId = employeeId;
        Program = program;
        GovernmentIdentificationId = governmentIdentificationId == Guid.Empty ? null : governmentIdentificationId;
        VerificationStatus = BenefitVerificationStatus.Unverified;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public BenefitStatutoryProgram Program { get; private set; }
    public Guid? GovernmentIdentificationId { get; private set; }
    public BenefitVerificationStatus VerificationStatus { get; private set; }
    public string? RegistrationReference { get; private set; }
    public DateOnly? RegistrationDate { get; private set; }
    public string? EmployerCoverageContext { get; private set; }
    public string? DocumentReference { get; private set; }
    public string? Notes { get; private set; }
    public DateTime? VerifiedAtUtc { get; private set; }
    public Guid? VerifiedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void LinkGovernmentId(Guid? governmentIdentificationId) =>
        GovernmentIdentificationId = governmentIdentificationId == Guid.Empty ? null : governmentIdentificationId;

    public void UpdateMetadata(BenefitVerificationStatus verificationStatus, string? registrationReference,
        DateOnly? registrationDate, string? employerCoverageContext, string? documentReference, string? notes,
        Guid actorUserId, DateTimeOffset now)
    {
        if (!Enum.IsDefined(verificationStatus)) throw new ArgumentException("Select a valid verification status.");
        if (registrationDate == DateOnly.MinValue) throw new ArgumentException("Registration date is not valid.");
        RegistrationReference = Optional(registrationReference, 100, "Registration reference");
        RegistrationDate = registrationDate;
        EmployerCoverageContext = Optional(employerCoverageContext, 500, "Employer coverage context");
        DocumentReference = Optional(documentReference, 300, "Document reference");
        Notes = Optional(notes, 1000, "Membership notes");
        if (verificationStatus == BenefitVerificationStatus.Verified)
        {
            if (VerificationStatus != BenefitVerificationStatus.Verified)
            {
                VerifiedAtUtc = now.UtcDateTime;
                VerifiedByUserId = actorUserId;
            }
        }
        else
        {
            VerifiedAtUtc = null;
            VerifiedByUserId = null;
        }
        VerificationStatus = verificationStatus;
    }

    private static void ValidateProgram(BenefitStatutoryProgram program)
    {
        if (!Enum.IsDefined(program))
            throw new ArgumentException("Select a valid statutory program.");
    }

    private static string? Optional(string? value, int length, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > length) throw new ArgumentException($"{label} must be at most {length} characters.");
        return trimmed;
    }
}
