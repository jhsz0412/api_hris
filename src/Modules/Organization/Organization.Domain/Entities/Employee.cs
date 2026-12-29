namespace Organization.Domain.Entities;

public sealed class Employee : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid PersonId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string EmployeeNumber { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = string.Empty;
    public string? NameSuffix { get; set; }
    public string? PreferredName { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? SexCode { get; set; }
    public string? CivilStatusCode { get; set; }
    public string? NationalityCode { get; set; }
    public string? WorkEmail { get; set; }
    public string? WorkPhone { get; set; }
    public string? WorkPhoneExtension { get; set; }
    public string? ProfilePhoto { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid PositionId { get; set; }
    public Guid? ReportsToEmployeeId { get; set; }
    public Guid? WorkLocationId { get; set; }
    public Guid EmploymentTypeId { get; set; }
    public Guid EmploymentStatusId { get; set; }
    public DateOnly OriginalHireDate { get; set; }
    public DateOnly CurrentEmploymentStartDate { get; set; }
    public DateOnly? RegularizationDate { get; set; }
    public DateOnly? SeparationDate { get; set; }
    public Guid? SeparationReasonId { get; set; }
    public string NormalizedEmployeeNumber { get; private set; } = string.Empty;
    public string? BiometricsId { get; set; }
    public bool IsArchived { get; private set; }
    public DateTime? ArchivedAtUtc { get; private set; }
    public Guid? ArchivedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public Guid AccessStamp { get; private set; } = Guid.NewGuid();

    public void Validate()
    {
        EmployeeNumber = NormalizeRequired(EmployeeNumber, 50, "Employee number");
        NormalizedEmployeeNumber = EmployeeNumber.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(FirstName) || string.IsNullOrWhiteSpace(LastName))
            throw new ArgumentException("Employee number and name are required.");
        FirstName = NormalizeRequired(FirstName, 100, "First name");
        MiddleName = NormalizeOptional(MiddleName, 100, "Middle name");
        LastName = NormalizeRequired(LastName, 100, "Last name");
        NameSuffix = NormalizeOptional(NameSuffix, 20, "Name suffix");
        PreferredName = NormalizeOptional(PreferredName, 100, "Preferred name");
        SexCode = NormalizeOptional(SexCode, 30, "Sex code");
        CivilStatusCode = NormalizeOptional(CivilStatusCode, 30, "Civil status code");
        NationalityCode = NormalizeOptional(NationalityCode, 3, "Nationality code");
        WorkEmail = NormalizeOptional(WorkEmail, 254, "Work email");
        WorkPhone = NormalizeOptional(WorkPhone, 30, "Work phone");
        WorkPhoneExtension = NormalizeOptional(WorkPhoneExtension, 10, "Work phone extension");
        ProfilePhoto = NormalizeOptional(ProfilePhoto, 500, "Profile photo");
        BiometricsId = NormalizeOptional(BiometricsId, 50, "Biometrics ID");
        if (ReportsToEmployeeId == Id) throw new ArgumentException("An employee cannot supervise themselves.");
        if (OriginalHireDate == default || CurrentEmploymentStartDate < OriginalHireDate ||
            SeparationDate < CurrentEmploymentStartDate || RegularizationDate < CurrentEmploymentStartDate)
            throw new ArgumentException("Check hire, employment start, regularization and separation dates.");
        if (SeparationReasonId.HasValue && !SeparationDate.HasValue)
            throw new ArgumentException("A separation reason requires a separation date.");
    }

    private static string NormalizeRequired(string? value, int maxLength, string fieldName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException("Employee number and name are required.");
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{fieldName} must be at most {maxLength} characters.");
        return normalized;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{fieldName} must be at most {maxLength} characters.");
        return normalized;
    }

    public void Archive(Guid actor)
    {
        IsArchived = true;
        ArchivedAtUtc = DateTime.UtcNow;
        ArchivedByUserId = actor;
        AccessStamp = Guid.NewGuid();
    }

    public void InvalidateAccess() => AccessStamp = Guid.NewGuid();

    public void Separate(DateOnly effectiveDate, Guid employmentStatusId, Guid separationReasonId, string executionReference)
    {
        if (SeparationDate.HasValue)
            throw new InvalidOperationException("Employment is already separated.");
        if (effectiveDate == default || effectiveDate < CurrentEmploymentStartDate)
            throw new ArgumentException("The separation date must be on or after the current employment start date.");
        if (employmentStatusId == Guid.Empty || separationReasonId == Guid.Empty)
            throw new ArgumentException("Select an employment status and separation reason.");
        if (string.IsNullOrWhiteSpace(executionReference))
            throw new ArgumentException("An execution reference is required for separation.");
        EmploymentStatusId = employmentStatusId;
        SeparationDate = effectiveDate;
        SeparationReasonId = separationReasonId;
        InvalidateAccess();
    }
}
