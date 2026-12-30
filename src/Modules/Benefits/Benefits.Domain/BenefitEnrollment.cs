using System.Text.Json;

namespace Benefits.Domain;

public enum BenefitEnrollmentStatus
{
    Pending = 1, Active, Suspended, Expired, Terminated, Cancelled
}

public enum BenefitPremiumArrangement { EmployerPaid = 1, Shared, EmployeePaid }

/// <summary>
/// An employee's coverage under a frozen published plan revision. Coverage dates, provider reference
/// and premium arrangement are captured per enrollment; status changes are append-only history.
/// </summary>
public sealed class BenefitEnrollment
{
    private BenefitEnrollment() { }

    public BenefitEnrollment(Guid companyId, Guid employeeId, Guid planId, Guid planRevisionId,
        int planRevisionNumber, string planCode, string planDefinitionJson, string categoryName,
        string benefitTypeName, BenefitAdministrationMethod administrationMethod, string? providerName,
        DateOnly coverageStartDate, DateOnly? coverageEndDate, string? providerReference,
        BenefitPremiumArrangement premiumArrangement, decimal employeePremiumAmount, decimal employerPremiumAmount)
    {
        CompanyId = BenefitValidation.Company(companyId);
        if (employeeId == Guid.Empty) throw new ArgumentException("An employee is required for a benefit enrollment.");
        if (planId == Guid.Empty || planRevisionId == Guid.Empty || planRevisionNumber < 1)
            throw new ArgumentException("A published plan revision is required for a benefit enrollment.");
        if (string.IsNullOrWhiteSpace(planDefinitionJson))
            throw new ArgumentException("A plan definition snapshot is required for a benefit enrollment.");
        try
        {
            _ = JsonSerializer.Deserialize<BenefitPlanDefinition>(planDefinitionJson)
                ?? throw new ArgumentException("The benefit plan definition snapshot is not valid.");
        }
        catch (JsonException)
        {
            throw new ArgumentException("The benefit plan definition snapshot is not valid.");
        }
        EmployeeId = employeeId;
        PlanId = planId;
        PlanRevisionId = planRevisionId;
        PlanRevisionNumber = planRevisionNumber;
        PlanCode = BenefitValidation.Code(planCode, "benefit plan");
        PlanDefinitionJson = planDefinitionJson;
        CategoryName = Required(categoryName, 100, "Category name");
        BenefitTypeName = Required(benefitTypeName, 100, "Benefit type name");
        if (!Enum.IsDefined(administrationMethod))
            throw new ArgumentException("Select a valid administration method.");
        AdministrationMethod = administrationMethod;
        ProviderName = Optional(providerName, 150, "Provider name");
        Status = BenefitEnrollmentStatus.Pending;
        UpdateDetails(coverageStartDate, coverageEndDate, providerReference, premiumArrangement,
            employeePremiumAmount, employerPremiumAmount);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid PlanId { get; private set; }
    public Guid PlanRevisionId { get; private set; }
    public int PlanRevisionNumber { get; private set; }
    public string PlanCode { get; private set; } = "";
    public string PlanDefinitionJson { get; private set; } = "";
    public string CategoryName { get; private set; } = "";
    public string BenefitTypeName { get; private set; } = "";
    public BenefitAdministrationMethod AdministrationMethod { get; private set; }
    public string? ProviderName { get; private set; }
    public BenefitEnrollmentStatus Status { get; private set; }
    public DateOnly CoverageStartDate { get; private set; }
    public DateOnly? CoverageEndDate { get; private set; }
    public string? ProviderReference { get; private set; }
    public BenefitPremiumArrangement PremiumArrangement { get; private set; }
    public decimal EmployeePremiumAmount { get; private set; }
    public decimal EmployerPremiumAmount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public BenefitPlanDefinition Definition() =>
        JsonSerializer.Deserialize<BenefitPlanDefinition>(PlanDefinitionJson)!;

    public void UpdateDetails(DateOnly coverageStartDate, DateOnly? coverageEndDate, string? providerReference,
        BenefitPremiumArrangement premiumArrangement, decimal employeePremiumAmount, decimal employerPremiumAmount)
    {
        if (Status is BenefitEnrollmentStatus.Expired or BenefitEnrollmentStatus.Terminated
            or BenefitEnrollmentStatus.Cancelled)
            throw new InvalidOperationException("Closed enrollments cannot be modified.");
        if (coverageStartDate == default) throw new ArgumentException("Provide an enrollment coverage start date.");
        if (coverageEndDate.HasValue && coverageEndDate.Value < coverageStartDate)
            throw new ArgumentException("Coverage end date cannot be earlier than its start date.");
        var definition = Definition();
        if (coverageStartDate < definition.EffectiveFrom)
            throw new ArgumentException($"Coverage cannot start before the plan effective date {definition.EffectiveFrom:yyyy-MM-dd}.");
        if (definition.EffectiveTo is DateOnly planEnd)
        {
            if (coverageStartDate > planEnd)
                throw new ArgumentException($"Coverage cannot start after the plan end date {planEnd:yyyy-MM-dd}.");
            if (coverageEndDate is DateOnly end && end > planEnd)
                throw new ArgumentException($"Coverage cannot end after the plan end date {planEnd:yyyy-MM-dd}.");
        }
        if (!Enum.IsDefined(premiumArrangement))
            throw new ArgumentException("Select a valid premium arrangement.");
        if (!BenefitValidation.Money(employeePremiumAmount) || !BenefitValidation.Money(employerPremiumAmount))
            throw new ArgumentException("Premium amounts must be zero or positive amounts with up to two decimal places.");
        if (premiumArrangement == BenefitPremiumArrangement.EmployerPaid && employeePremiumAmount != 0)
            throw new ArgumentException("Employer-paid arrangements cannot charge an employee premium.");
        if (premiumArrangement == BenefitPremiumArrangement.EmployeePaid && employerPremiumAmount != 0)
            throw new ArgumentException("Employee-paid arrangements cannot record an employer premium.");
        if (premiumArrangement == BenefitPremiumArrangement.Shared && employeePremiumAmount + employerPremiumAmount <= 0)
            throw new ArgumentException("Shared premium arrangements require an employee or employer premium amount.");
        CoverageStartDate = coverageStartDate;
        CoverageEndDate = coverageEndDate;
        ProviderReference = Optional(providerReference, 150, "Provider reference");
        PremiumArrangement = premiumArrangement;
        EmployeePremiumAmount = employeePremiumAmount;
        EmployerPremiumAmount = employerPremiumAmount;
    }

    public void Activate()
    {
        if (Status != BenefitEnrollmentStatus.Pending)
            throw new InvalidOperationException("Only pending enrollments can be activated.");
        Status = BenefitEnrollmentStatus.Active;
    }

    public void Suspend(string? reason)
    {
        RequireReason(reason, "A reason is required to suspend an enrollment.");
        if (Status != BenefitEnrollmentStatus.Active)
            throw new InvalidOperationException("Only active enrollments can be suspended.");
        Status = BenefitEnrollmentStatus.Suspended;
    }

    public void Reactivate()
    {
        if (Status != BenefitEnrollmentStatus.Suspended)
            throw new InvalidOperationException("Only suspended enrollments can be reactivated.");
        Status = BenefitEnrollmentStatus.Active;
    }

    public void Expire(DateOnly? effectiveDate = null)
    {
        if (Status is not (BenefitEnrollmentStatus.Active or BenefitEnrollmentStatus.Suspended))
            throw new InvalidOperationException("Only active or suspended enrollments can expire.");
        ApplyEffectiveEnd(effectiveDate);
        Status = BenefitEnrollmentStatus.Expired;
    }

    public void Terminate(string? reason, DateOnly? effectiveDate = null)
    {
        RequireReason(reason, "A reason is required to terminate an enrollment.");
        if (Status is not (BenefitEnrollmentStatus.Pending or BenefitEnrollmentStatus.Active
            or BenefitEnrollmentStatus.Suspended))
            throw new InvalidOperationException("This enrollment can no longer be terminated.");
        ApplyEffectiveEnd(effectiveDate);
        Status = BenefitEnrollmentStatus.Terminated;
    }

    public void Cancel(string? reason)
    {
        RequireReason(reason, "A reason is required to cancel an enrollment.");
        if (Status != BenefitEnrollmentStatus.Pending)
            throw new InvalidOperationException("Only pending enrollments can be cancelled.");
        Status = BenefitEnrollmentStatus.Cancelled;
    }

    private void ApplyEffectiveEnd(DateOnly? effectiveDate)
    {
        if (!effectiveDate.HasValue) return;
        if (effectiveDate.Value < CoverageStartDate)
            throw new ArgumentException("The effective date cannot be earlier than the coverage start date.");
        if (!CoverageEndDate.HasValue || effectiveDate.Value < CoverageEndDate.Value)
            CoverageEndDate = effectiveDate;
    }

    private static void RequireReason(string? reason, string message)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000) throw new ArgumentException(message);
    }

    private static string Required(string? value, int length, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > length)
            throw new ArgumentException($"{label} is required and must be at most {length} characters.");
        return value.Trim();
    }

    private static string? Optional(string? value, int length, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > length) throw new ArgumentException($"{label} must be at most {length} characters.");
        return trimmed;
    }
}

/// <summary>
/// Snapshots an Organization dependent for benefit coverage. The snapshot preserves the dependent's
/// details at enrollment time while verification metadata and additional premiums stay in Benefits.
/// </summary>
public sealed class BenefitEnrollmentDependent
{
    private BenefitEnrollmentDependent() { }

    public BenefitEnrollmentDependent(Guid companyId, Guid enrollmentId, Guid organizationDependentId,
        string fullName, string relationship, DateOnly? dateOfBirth, string? sexCode,
        decimal additionalPremiumAmount, string? documentReference)
    {
        CompanyId = BenefitValidation.Company(companyId);
        if (enrollmentId == Guid.Empty || organizationDependentId == Guid.Empty)
            throw new ArgumentException("A dependent from the employee's Organization profile is required.");
        EnrollmentId = enrollmentId;
        OrganizationDependentId = organizationDependentId;
        FullName = Required(fullName, 200, "Dependent name");
        Relationship = Required(relationship, 100, "Dependent relationship");
        if (dateOfBirth == DateOnly.MinValue) throw new ArgumentException("Dependent birth date is not valid.");
        DateOfBirth = dateOfBirth;
        SexCode = Optional(sexCode, 20, "Dependent sex");
        VerificationStatus = BenefitVerificationStatus.Unverified;
        Apply(additionalPremiumAmount, documentReference, BenefitVerificationStatus.Unverified, null, Guid.Empty,
            default);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EnrollmentId { get; private set; }
    public Guid OrganizationDependentId { get; private set; }
    public string FullName { get; private set; } = "";
    public string Relationship { get; private set; } = "";
    public DateOnly? DateOfBirth { get; private set; }
    public string? SexCode { get; private set; }
    public decimal AdditionalPremiumAmount { get; private set; }
    public DateOnly? CoverageStartDate { get; private set; }
    public DateOnly? CoverageEndDate { get; private set; }
    public decimal? CoverageLimit { get; private set; }
    public BenefitVerificationStatus VerificationStatus { get; private set; }
    public string? DocumentReference { get; private set; }
    public string? Notes { get; private set; }
    public DateTime? VerifiedAtUtc { get; private set; }
    public Guid? VerifiedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void SetCoverage(BenefitEnrollment parent, DateOnly? from, DateOnly? to, decimal? limit)
    {
        if (parent.Id != EnrollmentId || parent.CompanyId != CompanyId)
            throw new ArgumentException("The coverage must belong to the enrollment.");
        var plan = parent.Definition();
        if (plan.AllowedDependentRelationships is { Length: > 0 } relationships &&
            !relationships.Any(value => string.Equals(value.Trim(), Relationship, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("This relationship is ineligible for dependent coverage.");
        var start = from ?? parent.CoverageStartDate;
        var end = to ?? parent.CoverageEndDate;
        if (start < parent.CoverageStartDate || start > parent.CoverageEndDate || end < start ||
            parent.CoverageEndDate is DateOnly parentEnd && end > parentEnd)
            throw new ArgumentException("Dependent dates must fall within the enrollment coverage.");
        if (limit is decimal value && (!BenefitValidation.MoneyPositive(value) ||
            plan.CoverageAmount > 0 && value > plan.CoverageAmount))
            throw new ArgumentException("The dependent coverage limit must be positive and within the plan limit.");
        CoverageStartDate = start;
        CoverageEndDate = to;
        CoverageLimit = limit;
    }

    public void UpdateVerification(decimal additionalPremiumAmount, string? documentReference,
        BenefitVerificationStatus verificationStatus, string? notes, Guid actorUserId, DateTimeOffset now)
    {
        Apply(additionalPremiumAmount, documentReference, verificationStatus, notes, actorUserId, now);
        if (verificationStatus == BenefitVerificationStatus.Verified)
        {
            if (VerifiedAtUtc is null)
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

    private void Apply(decimal additionalPremiumAmount, string? documentReference,
        BenefitVerificationStatus verificationStatus, string? notes, Guid actorUserId, DateTimeOffset now)
    {
        if (!BenefitValidation.Money(additionalPremiumAmount))
            throw new ArgumentException("Additional premium must be zero or a positive amount with up to two decimal places.");
        if (!Enum.IsDefined(verificationStatus))
            throw new ArgumentException("Select a valid dependent verification status.");
        var document = Optional(documentReference, 300, "Document reference");
        if (verificationStatus == BenefitVerificationStatus.Verified && document is null)
            throw new ArgumentException("A document reference is required to verify dependent coverage.");
        AdditionalPremiumAmount = additionalPremiumAmount;
        DocumentReference = document;
        Notes = Optional(notes, 1000, "Dependent notes");
        if (actorUserId != Guid.Empty)
        {
            if (UpdatedAtUtc is null) CreatedByUserId = actorUserId;
            UpdatedAtUtc = now.UtcDateTime;
            UpdatedByUserId = actorUserId;
        }
    }

    private static string Required(string? value, int length, string label)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > length)
            throw new ArgumentException($"{label} is required and must be at most {length} characters.");
        return value.Trim();
    }

    private static string? Optional(string? value, int length, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > length) throw new ArgumentException($"{label} must be at most {length} characters.");
        return trimmed;
    }
}

/// <summary>
/// Append-only enrollment history. Rows are never updated or deleted and record who changed status
/// and why.
/// </summary>
public sealed class BenefitEnrollmentHistory
{
    private BenefitEnrollmentHistory() { }

    public BenefitEnrollmentHistory(Guid companyId, Guid enrollmentId, string action,
        BenefitEnrollmentStatus? fromStatus, BenefitEnrollmentStatus? toStatus, string? reason, string? details,
        Guid? actorUserId, DateTimeOffset occurredAt, Guid? operationId = null)
    {
        if (operationId is Guid operation && operation != Guid.Empty) Id = operation;
        CompanyId = BenefitValidation.Company(companyId);
        if (enrollmentId == Guid.Empty) throw new ArgumentException("An enrollment is required for history.");
        EnrollmentId = enrollmentId;
        if (string.IsNullOrWhiteSpace(action) || action.Trim().Length > 50)
            throw new ArgumentException("Provide a valid enrollment history action.");
        Action = action.Trim();
        FromStatus = fromStatus;
        ToStatus = toStatus;
        Reason = Optional(reason, 1000, "History reason");
        Details = Optional(details, 2000, "History details");
        ActorUserId = actorUserId;
        OccurredAtUtc = occurredAt.UtcDateTime;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EnrollmentId { get; private set; }
    public string Action { get; private set; } = "";
    public BenefitEnrollmentStatus? FromStatus { get; private set; }
    public BenefitEnrollmentStatus? ToStatus { get; private set; }
    public string? Reason { get; private set; }
    public string? Details { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    private static string? Optional(string? value, int length, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > length) throw new ArgumentException($"{label} must be at most {length} characters.");
        return trimmed;
    }
}
