namespace EmployeeRelations.Domain;

public enum IncidentReportStatus
{
    Draft = 0,
    Submitted = 1,
    UnderReview = 2,
    Accepted = 3,
    Dismissed = 4,
    ConvertedToCase = 5
}

public enum IncidentParticipantRole
{
    Respondent = 0,
    InvolvedEmployee = 1,
    Reporter = 2,
    Observer = 3
}

public sealed class IncidentReport
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string ReportNumber { get; set; } = string.Empty;
    public string NormalizedReportNumber { get; private set; } = string.Empty;
    public Guid ReporterEmployeeId { get; set; }
    public Guid? IncidentTypeId { get; set; }
    public DateTime IncidentAtUtc { get; set; }
    public string Location { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? AllegedViolations { get; set; }
    public string? EvidenceRemarks { get; set; }
    public string? Remarks { get; set; }
    public IncidentReportStatus Status { get; set; } = IncidentReportStatus.Draft;
    public string? AssessmentRemarks { get; set; }
    public string? DismissalReason { get; set; }
    public Guid? ConvertedCaseId { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }
    public DateTime? AssessedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<IncidentParticipant> Participants { get; private set; } = [];
    public List<IncidentWitness> Witnesses { get; private set; } = [];
    public List<IncidentAttachment> Attachments { get; private set; } = [];

    public void Validate()
    {
        ReportNumber = ReportNumber?.Trim() ?? string.Empty;
        Location = Location?.Trim() ?? string.Empty;
        Description = Description?.Trim() ?? string.Empty;
        NormalizedReportNumber = ReportNumber.ToUpperInvariant();
        AllegedViolations = string.IsNullOrWhiteSpace(AllegedViolations) ? null : AllegedViolations.Trim();
        EvidenceRemarks = string.IsNullOrWhiteSpace(EvidenceRemarks) ? null : EvidenceRemarks.Trim();
        Remarks = string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim();
        AssessmentRemarks = string.IsNullOrWhiteSpace(AssessmentRemarks) ? null : AssessmentRemarks.Trim();
        DismissalReason = string.IsNullOrWhiteSpace(DismissalReason) ? null : DismissalReason.Trim();
        if (string.IsNullOrWhiteSpace(ReportNumber)) throw new ArgumentException("Incident report number is required.");
        if (ReportNumber.Length > 50) throw new ArgumentException("Incident report number must be at most 50 characters.");
        if (ReporterEmployeeId == Guid.Empty) throw new ArgumentException("Reporter employee is required.");
        if (string.IsNullOrWhiteSpace(Location) || Location.Length > 300)
            throw new ArgumentException("Incident location is required and must be at most 300 characters.");
        if (string.IsNullOrWhiteSpace(Description) || Description.Length > 10000)
            throw new ArgumentException("Incident description is required and must be at most 10000 characters.");
        if (IncidentAtUtc == default) throw new ArgumentException("Incident date and time are required.");
    }
}

public sealed class IncidentParticipant
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid IncidentReportId { get; set; }
    public Guid EmployeeId { get; set; }
    public IncidentParticipantRole Role { get; set; }
    public string? Remarks { get; set; }
}

public sealed class IncidentWitness
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid IncidentReportId { get; set; }
    public Guid? EmployeeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? ContactDetails { get; set; }
    public string? Remarks { get; set; }
}

public sealed class IncidentAttachment
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid IncidentReportId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long FileSize { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public bool IsRemoved { get; set; }
    public DateTime UploadedAtUtc { get; private set; }
    public Guid? UploadedByUserId { get; private set; }
}
