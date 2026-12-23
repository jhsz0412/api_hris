namespace Organization.Domain.Entities;

public sealed class Employee
{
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
        EmployeeNumber = EmployeeNumber.Trim();
        NormalizedEmployeeNumber = EmployeeNumber.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(EmployeeNumber) || string.IsNullOrWhiteSpace(FirstName) || string.IsNullOrWhiteSpace(LastName))
            throw new ArgumentException("Employee number and name are required.");
        if (ReportsToEmployeeId == Id) throw new ArgumentException("An employee cannot supervise themselves.");
        if (OriginalHireDate == default || CurrentEmploymentStartDate < OriginalHireDate ||
            SeparationDate < CurrentEmploymentStartDate || RegularizationDate < CurrentEmploymentStartDate)
            throw new ArgumentException("Check hire, employment start, regularization and separation dates.");
        if (SeparationReasonId.HasValue && !SeparationDate.HasValue)
            throw new ArgumentException("A separation reason requires a separation date.");
    }

    public void Archive(Guid actor)
    {
        IsArchived = true;
        ArchivedAtUtc = DateTime.UtcNow;
        ArchivedByUserId = actor;
        AccessStamp = Guid.NewGuid();
    }

    public void InvalidateAccess() => AccessStamp = Guid.NewGuid();
}
