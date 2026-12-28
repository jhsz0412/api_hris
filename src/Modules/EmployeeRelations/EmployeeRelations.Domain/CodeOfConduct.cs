namespace EmployeeRelations.Domain;

public enum ConductPolicyStatus
{
    Draft = 0,
    Published = 1,
    Inactive = 2,
    Superseded = 3
}

public enum ConductPolicyVersionStatus
{
    Draft = 0,
    Published = 1,
    Superseded = 2,
    Inactive = 3
}

public sealed class ConductPolicy
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ConductPolicyStatus Status { get; set; } = ConductPolicyStatus.Draft;
    public int CurrentVersion { get; set; } = 1;
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<ConductPolicyVersion> Versions { get; private set; } = [];

    public void Validate()
    {
        Code = Code?.Trim() ?? string.Empty;
        Name = Name?.Trim() ?? string.Empty;
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Policy code and name are required.");
        if (Code.Length > 30) throw new ArgumentException("Policy code must be at most 30 characters.");
        if (Name.Length > 100) throw new ArgumentException("Policy name must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Policy description must be at most 500 characters.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') || !char.IsLetterOrDigit(Code[0]))
            throw new ArgumentException("Policy code may contain only letters, digits, hyphens, underscores or dots, and must start with a letter or digit.");
        if (EffectiveTo.HasValue && EffectiveTo.Value < EffectiveFrom)
            throw new ArgumentException("Policy end date must be on or after the effective date.");
    }

    public ConductPolicyVersion CreateDraftVersion(string title, string policyText)
    {
        if (Status != ConductPolicyStatus.Draft)
            throw new InvalidOperationException("Only draft policies can create or edit policy versions.");
        var version = new ConductPolicyVersion
        {
            CompanyId = CompanyId,
            PolicyId = Id,
            Version = CurrentVersion,
            Title = title,
            PolicyText = policyText,
            EffectiveFrom = EffectiveFrom,
            EffectiveTo = EffectiveTo,
            Status = ConductPolicyVersionStatus.Draft
        };
        version.Validate();
        Versions.Add(version);
        return version;
    }
}

public sealed class ConductPolicyVersion
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid PolicyId { get; set; }
    public int Version { get; set; }
    public string Title { get; set; } = string.Empty;
    public string PolicyText { get; set; } = string.Empty;
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public ConductPolicyVersionStatus Status { get; set; } = ConductPolicyVersionStatus.Draft;
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Title = Title?.Trim() ?? string.Empty;
        PolicyText = PolicyText?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(Title)) throw new ArgumentException("Policy version title is required.");
        if (PolicyText.Length > 20000) throw new ArgumentException("Policy text must be at most 20000 characters.");
        if (EffectiveTo.HasValue && EffectiveTo.Value < EffectiveFrom)
            throw new ArgumentException("Policy version end date must be on or after the effective date.");
    }
}

public sealed class ViolationCategory
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? SeverityLevelId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<PolicyOffense> Offenses { get; private set; } = [];

    public void Validate()
    {
        Code = Code?.Trim() ?? string.Empty;
        Name = Name?.Trim() ?? string.Empty;
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Violation category code and name are required.");
        if (Code.Length > 30 || Name.Length > 100)
            throw new ArgumentException("Violation category code and name exceed configured limits.");
        if (Description is { Length: > 500 })
            throw new ArgumentException("Violation category description must be at most 500 characters.");
    }
}

public sealed class PolicyOffense
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ViolationCategoryId { get; set; }
    public Guid? PolicyId { get; set; }
    public Guid? PolicyVersionId { get; set; }
    public Guid? SeverityLevelId { get; set; }
    public Guid? RecommendedSanctionTypeId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; private set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        Code = Code?.Trim() ?? string.Empty;
        Name = Name?.Trim() ?? string.Empty;
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Offense code and name are required.");
        if (Code.Length > 30 || Name.Length > 100)
            throw new ArgumentException("Offense code and name exceed configured limits.");
        if (Description is { Length: > 500 })
            throw new ArgumentException("Offense description must be at most 500 characters.");
        if (EffectiveTo.HasValue && EffectiveTo.Value < EffectiveFrom)
            throw new ArgumentException("Offense end date must be on or after the effective date.");
    }
}
