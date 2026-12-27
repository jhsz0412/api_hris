namespace Organization.Domain.Entities;

public sealed class Department : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid? ParentDepartmentId { get; set; }
    public Guid? DepartmentHeadEmployeeId { get; set; }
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
            throw new ArgumentException("Department code and name are required.");
        if (Code.Length > 30) throw new ArgumentException("Department code must be at most 30 characters.");
        if (Name.Length > 100) throw new ArgumentException("Department name must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Department description must be at most 500 characters.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.'))
            throw new ArgumentException("Department code may contain only letters, digits, hyphens, underscores or dots.");
        if (ParentDepartmentId == Id) throw new ArgumentException("A department cannot be its own parent.");
        if (SortOrder < 0) throw new ArgumentException("Sort order cannot be negative.");
    }
}
