namespace Organization.Domain.Entities;

public sealed class EmploymentType : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Code = Code.Trim();
        Name = Name.Trim();
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Employment type code and name are required.");
        if (Code.Length > 30) throw new ArgumentException("Employment type code must be at most 30 characters.");
        if (Name.Length > 100) throw new ArgumentException("Employment type name must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Employment type description must be at most 500 characters.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') || !char.IsLetterOrDigit(Code[0]))
            throw new ArgumentException("Employment type code may contain only letters, digits, hyphens, underscores or dots, and must start with a letter or digit.");
        if (SortOrder is < 0 or > 100000) throw new ArgumentException("Sort order must be between 0 and 100000.");
    }
}

public sealed class EmploymentStatus : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool AllowsAccess { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Code = Code.Trim();
        Name = Name.Trim();
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Employment status code and name are required.");
        if (Code.Length > 30) throw new ArgumentException("Employment status code must be at most 30 characters.");
        if (Name.Length > 100) throw new ArgumentException("Employment status name must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Employment status description must be at most 500 characters.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') || !char.IsLetterOrDigit(Code[0]))
            throw new ArgumentException("Employment status code may contain only letters, digits, hyphens, underscores or dots, and must start with a letter or digit.");
        if (SortOrder is < 0 or > 100000) throw new ArgumentException("Sort order must be between 0 and 100000.");
    }
}

public sealed class EmploymentStatusTransition : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid FromStatusId { get; set; }
    public Guid ToStatusId { get; set; }
}

public sealed class WorkLocation : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}

public sealed class SeparationReason : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}
