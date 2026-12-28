namespace PersonnelManagement.Domain;

public interface ICompanyPersonnelRecord
{
    Guid CompanyId { get; set; }
}

// Company-scoped reference values shared by contract types and employee movement types.
public abstract class PersonnelReferenceRecord : ICompanyPersonnelRecord
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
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

    public void Validate()
    {
        Code = Code?.Trim() ?? string.Empty;
        Name = Name?.Trim() ?? string.Empty;
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        NormalizedCode = Code.ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
            throw new ArgumentException("Code and name are required.");
        if (Code.Length > 30) throw new ArgumentException("Code must be at most 30 characters.");
        if (Name.Length > 100) throw new ArgumentException("Name must be at most 100 characters.");
        if (Description is { Length: > 500 }) throw new ArgumentException("Description must be at most 500 characters.");
        if (!Code.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') || !char.IsLetterOrDigit(Code[0]))
            throw new ArgumentException("Code may contain only letters, digits, hyphens, underscores or dots, and must start with a letter or digit.");
    }
}

public sealed class ContractType : PersonnelReferenceRecord;

public sealed class EmployeeMovementType : PersonnelReferenceRecord;

public sealed record DefaultPersonnelReference(string Code, string Name, string Description);

public static class PersonnelReferenceDefaults
{
    public static readonly DefaultPersonnelReference[] ContractTypes =
    [
        new("PERMANENT", "Permanent", "Open-ended regular employment contract."),
        new("FIXED-TERM", "Fixed-Term", "Contract with a defined start and end date."),
        new("PROBATIONARY", "Probationary", "Probationary employment pending regularization."),
        new("PROJECT-BASED", "Project-Based", "Contract tied to a defined project or scope of work."),
        new("SEASONAL", "Seasonal", "Contract for a recurring seasonal period."),
        new("CASUAL", "Casual", "Casual employment with no fixed term."),
    ];

    public static readonly DefaultPersonnelReference[] MovementTypes =
    [
        new("PROMOTION", "Promotion", "Move to a higher-level role or classification."),
        new("DEMOTION", "Demotion", "Move to a lower-level role or classification."),
        new("DEPARTMENT-TRANSFER", "Department Transfer", "Transfer to another department within the same company."),
        new("COMPANY-TRANSFER", "Company Transfer", "Transfer from one company to another while preserving the shared person identity."),
        new("REASSIGNMENT", "Reassignment", "Change of assignment, supervisor or work location."),
        new("POSITION-CHANGE", "Position Change", "Change of position without a promotion or demotion."),
        new("REGULARIZATION", "Regularization", "Conversion to regular employment status after probation."),
        new("SECONDMENT", "Secondment", "Temporary assignment to another team, role or company."),
        new("CONCURRENT-ASSIGNMENT", "Concurrent Assignment", "Additional assignment held alongside the primary employment."),
    ];
}
