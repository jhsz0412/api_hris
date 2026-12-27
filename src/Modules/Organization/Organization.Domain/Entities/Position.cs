namespace Organization.Domain.Entities;

public sealed class Position : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? JobLevel { get; set; }
    public string? JobClassification { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Code = Code.Trim();
        Title = Title.Trim();
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        JobLevel = string.IsNullOrWhiteSpace(JobLevel) ? null : JobLevel.Trim();
        JobClassification = string.IsNullOrWhiteSpace(JobClassification) ? null : JobClassification.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Title))
            throw new ArgumentException("Position code and title are required.");
        if (Code.Length > 30) throw new ArgumentException("Position code must be at most 30 characters.");
        if (Title.Length > 100) throw new ArgumentException("Position title must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Position description must be at most 500 characters.");
        if (JobLevel is { Length: > 60 }) throw new ArgumentException("Job level must be at most 60 characters.");
        if (JobClassification is { Length: > 60 }) throw new ArgumentException("Job classification must be at most 60 characters.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.'))
            throw new ArgumentException("Position code may contain only letters, digits, hyphens, underscores or dots.");
    }
}
