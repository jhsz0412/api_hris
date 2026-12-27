namespace Leave.Domain;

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
}

public sealed class LeaveTypeEligibility : ICompanyLeaveRecord
{
    public Guid CompanyId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public Guid EmploymentTypeId { get; set; }
    public bool IsEligible { get; set; }
}
