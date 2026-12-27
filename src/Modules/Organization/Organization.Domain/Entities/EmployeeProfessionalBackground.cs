namespace Organization.Domain.Entities;

public static class EmployeeProfessionalRules
{
    public const int ExpiringSoonDays = 30;

    public static void ValidateRequiredDate(DateOnly date, string label)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (date == default) throw new ArgumentException($"{label} is required.");
        if (date > today) throw new ArgumentException($"{label} cannot be in the future.");
    }

    public static void ValidatePeriod(DateOnly startDate, DateOnly? endDate, string startLabel, string endLabel)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (startDate == default) throw new ArgumentException($"{startLabel} is required.");
        if (startDate > today) throw new ArgumentException($"{startLabel} cannot be in the future.");
        if (endDate.HasValue && endDate.Value == default)
            throw new ArgumentException($"{endLabel} is not valid.");
        if (endDate.HasValue && endDate.Value < startDate)
            throw new ArgumentException($"{endLabel} cannot precede the {startLabel.ToLowerInvariant()}.");
        if (endDate.HasValue && endDate.Value > today)
            throw new ArgumentException($"{endLabel} cannot be in the future.");
    }

    public static bool IsExpired(DateOnly? expirationDate, DateOnly today) =>
        expirationDate.HasValue && expirationDate.Value < today;

    public static bool IsExpiringSoon(DateOnly? expirationDate, DateOnly today) =>
        expirationDate.HasValue && expirationDate.Value >= today &&
        expirationDate.Value <= today.AddDays(ExpiringSoonDays);
}

public sealed class EmployeeEducation : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string EducationLevel { get; set; } = string.Empty;
    public string School { get; set; } = string.Empty;
    public string? Degree { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Honors { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for an education record.");
        EducationLevel = EmployeeProfileRules.NormalizeRequired(EducationLevel, 100, "Education level");
        School = EmployeeProfileRules.NormalizeRequired(School, 200, "School");
        Degree = EmployeeProfileRules.NormalizeOptional(Degree, 200, "Degree or course");
        EmployeeProfessionalRules.ValidatePeriod(StartDate, EndDate, "Start date", "End date");
        Honors = EmployeeProfileRules.NormalizeOptional(Honors, 200, "Honors");
    }
}

public sealed class EmployeeWorkExperience : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string Employer { get; set; } = string.Empty;
    public string Position { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Responsibilities { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a work experience record.");
        Employer = EmployeeProfileRules.NormalizeRequired(Employer, 200, "Employer");
        Position = EmployeeProfileRules.NormalizeRequired(Position, 200, "Position");
        EmployeeProfessionalRules.ValidatePeriod(StartDate, EndDate, "Start date", "End date");
        Responsibilities = EmployeeProfileRules.NormalizeOptional(Responsibilities, 2000, "Responsibilities");
    }
}

public sealed class EmployeeEligibility : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string EligibilityType { get; set; } = string.Empty;
    public string? Rating { get; set; }
    public DateOnly ExaminationDate { get; set; }
    public string? LicenseReference { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for an eligibility record.");
        EligibilityType = EmployeeProfileRules.NormalizeRequired(EligibilityType, 200, "Eligibility type");
        Rating = EmployeeProfileRules.NormalizeOptional(Rating, 50, "Rating");
        EmployeeProfessionalRules.ValidateRequiredDate(ExaminationDate, "Examination date");
        LicenseReference = EmployeeProfileRules.NormalizeOptional(LicenseReference, 100, "License reference");
    }
}

public sealed class EmployeeLicense : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string LicenseName { get; set; } = string.Empty;
    public string LicenseNumber { get; set; } = string.Empty;
    public string IssuingAuthority { get; set; } = string.Empty;
    public DateOnly IssueDate { get; set; }
    public DateOnly? ExpirationDate { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a license record.");
        LicenseName = EmployeeProfileRules.NormalizeRequired(LicenseName, 200, "License name or title");
        LicenseNumber = EmployeeProfileRules.NormalizeRequired(LicenseNumber, 100, "License number");
        IssuingAuthority = EmployeeProfileRules.NormalizeRequired(IssuingAuthority, 200, "Issuing authority");
        EmployeeProfessionalRules.ValidateRequiredDate(IssueDate, "Issue date");
        if (ExpirationDate.HasValue && ExpirationDate.Value == default)
            throw new ArgumentException("Expiration date is not valid.");
        if (ExpirationDate.HasValue && ExpirationDate.Value < IssueDate)
            throw new ArgumentException("Expiration date cannot precede the issue date.");
    }
}

public sealed class EmployeeTraining : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string TrainingTitle { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public decimal TrainingHours { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a training record.");
        TrainingTitle = EmployeeProfileRules.NormalizeRequired(TrainingTitle, 200, "Training title");
        Provider = EmployeeProfileRules.NormalizeRequired(Provider, 200, "Training provider");
        EmployeeProfessionalRules.ValidatePeriod(StartDate, EndDate, "Start date", "End date");
        if (TrainingHours <= 0) throw new ArgumentException("Training hours must be greater than zero.");
        if (TrainingHours > 10000) throw new ArgumentException("Training hours must be at most 10000.");
        if (decimal.Round(TrainingHours, 2) != TrainingHours)
            throw new ArgumentException("Training hours can have at most two decimal places.");
    }
}

public sealed class EmployeeSkill : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string SkillName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Proficiency { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a skill record.");
        SkillName = EmployeeProfileRules.NormalizeRequired(SkillName, 150, "Skill name");
        Category = EmployeeProfileRules.NormalizeRequired(Category, 100, "Skill category");
        Proficiency = EmployeeProfileRules.NormalizeRequired(Proficiency, 50, "Proficiency");
    }
}

public sealed class EmployeeReference : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public string ReferenceName { get; set; } = string.Empty;
    public string Relationship { get; set; } = string.Empty;
    public string ContactDetails { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for a professional reference.");
        ReferenceName = EmployeeProfileRules.NormalizeRequired(ReferenceName, 200, "Reference name");
        Relationship = EmployeeProfileRules.NormalizeRequired(Relationship, 100, "Relationship");
        ContactDetails = EmployeeProfileRules.NormalizeRequired(ContactDetails, 300, "Contact details");
    }
}
