namespace EmployeeRelations.Domain;

public abstract class EmployeeRelationsReferenceRecord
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

public sealed class IncidentType : EmployeeRelationsReferenceRecord;
public sealed class ViolationClassification : EmployeeRelationsReferenceRecord;
public sealed class SeverityLevel : EmployeeRelationsReferenceRecord;
public sealed class DisciplinaryActionType : EmployeeRelationsReferenceRecord;
public sealed class CaseClosureReason : EmployeeRelationsReferenceRecord;

public sealed record EmployeeRelationsDefault(string Code, string Name, string Description);

public static class EmployeeRelationsReferenceDefaults
{
    public static readonly EmployeeRelationsDefault[] IncidentTypes =
    [
        new("MISCONDUCT", "Misconduct", "Reported misconduct or workplace incident."),
        new("POLICY-VIOLATION", "Policy Violation", "Alleged violation of a company policy."),
        new("WORKPLACE-CONFLICT", "Workplace Conflict", "Conflict or dispute among employees."),
        new("SAFETY", "Safety Incident", "Incident with health, safety or security implications."),
        new("OTHER", "Other", "Other employee relations incident.")
    ];

    public static readonly EmployeeRelationsDefault[] ViolationClassifications =
    [
        new("MAJOR", "Major", "Major violation classification."),
        new("MINOR", "Minor", "Minor violation classification."),
        new("GRAVE", "Grave", "Grave violation classification."),
        new("NON-VIOLATION", "No Violation", "Reported matter not established as a policy violation.")
    ];

    public static readonly EmployeeRelationsDefault[] SeverityLevels =
    [
        new("LOW", "Low", "Low severity."),
        new("MODERATE", "Moderate", "Moderate severity."),
        new("HIGH", "High", "High severity."),
        new("CRITICAL", "Critical", "Critical severity.")
    ];

    public static readonly EmployeeRelationsDefault[] DisciplinaryActionTypes =
    [
        new("VERBAL-WARNING", "Verbal Warning", "Recorded verbal warning."),
        new("WRITTEN-WARNING", "Written Warning", "Written warning."),
        new("REPRIMAND", "Reprimand", "Formal reprimand."),
        new("SUSPENSION", "Suspension", "Suspension subject to due-process and execution controls."),
        new("DISMISSAL-RECOMMENDATION", "Dismissal Recommendation", "Recommendation only; separate authorization and execution required."),
        new("OTHER", "Other", "Other configurable disciplinary action.")
    ];

    public static readonly EmployeeRelationsDefault[] CaseClosureReasons =
    [
        new("RESOLVED", "Resolved", "The case was resolved after evaluation."),
        new("DISMISSED", "Dismissed", "The case was dismissed."),
        new("NO-ACTION", "No Action", "No disciplinary action was authorized."),
        new("WITHDRAWN", "Withdrawn", "The case or complaint was withdrawn."),
        new("INSUFFICIENT-EVIDENCE", "Insufficient Evidence", "The case was closed due to insufficient evidence.")
    ];
}
