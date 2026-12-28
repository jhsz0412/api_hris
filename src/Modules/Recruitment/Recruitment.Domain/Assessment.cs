namespace Recruitment.Domain;

public enum CandidateAssessmentStatus { Pending = 1, Completed, Passed, Failed, Cancelled }
public enum CandidateVerificationStatus { Pending = 1, InProgress, Verified, Concern, Cancelled }

public sealed class CandidateAssessment
{
    private CandidateAssessment() { }

    public CandidateAssessment(Guid companyId, Guid applicationId, Guid typeId, Guid? assignedToEmployeeId,
        string? instructions, DateOnly? scheduledOn, DateOnly? dueOn, decimal? maximumScore, decimal? passingScore,
        Guid assignedByUserId, DateTime now)
    {
        if (companyId == Guid.Empty || applicationId == Guid.Empty || typeId == Guid.Empty || assignedByUserId == Guid.Empty ||
            assignedToEmployeeId == Guid.Empty)
            throw new ArgumentException("A company, application, assessment type and assigning user are required.");
        CompanyId = companyId;
        ApplicationId = applicationId;
        TypeId = typeId;
        AssignedToEmployeeId = assignedToEmployeeId;
        AssignedByUserId = assignedByUserId;
        CreatedByUserId = assignedByUserId;
        CreatedAtUtc = now;
        Configure(instructions, scheduledOn, dueOn, maximumScore, passingScore);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public Guid TypeId { get; private set; }
    public Guid? AssignedToEmployeeId { get; private set; }
    public Guid AssignedByUserId { get; private set; }
    public string? Instructions { get; private set; }
    public DateOnly? ScheduledOn { get; private set; }
    public DateOnly? DueOn { get; private set; }
    public decimal? MaximumScore { get; private set; }
    public decimal? PassingScore { get; private set; }
    public decimal? Score { get; private set; }
    public CandidateAssessmentStatus Status { get; private set; } = CandidateAssessmentStatus.Pending;
    public Guid? EvaluatorEmployeeId { get; private set; }
    public Guid? ResultEnteredByUserId { get; private set; }
    public string? Remarks { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Configure(string? instructions, DateOnly? scheduledOn, DateOnly? dueOn,
        decimal? maximumScore, decimal? passingScore)
    {
        if (Status != CandidateAssessmentStatus.Pending) throw new InvalidOperationException("Only pending assessments can be changed.");
        if (scheduledOn.HasValue && dueOn < scheduledOn ||
            maximumScore is < 0 or > 999999999.99m ||
            passingScore is < 0 or > 999999999.99m ||
            maximumScore.HasValue != passingScore.HasValue ||
            maximumScore.HasValue && passingScore > maximumScore)
            throw new ArgumentException("Check the assessment dates and score thresholds.");
        Instructions = Clean(instructions, 2000, "Instructions");
        ScheduledOn = scheduledOn;
        DueOn = dueOn;
        MaximumScore = maximumScore;
        PassingScore = passingScore;
    }

    public void RecordResult(Guid evaluatorEmployeeId, Guid enteredByUserId, decimal? score, string? remarks, DateTime now)
    {
        if (Status != CandidateAssessmentStatus.Pending) throw new InvalidOperationException("Only pending assessments can receive a result.");
        if (evaluatorEmployeeId == Guid.Empty || enteredByUserId == Guid.Empty || score is < 0 or > 999999999.99m ||
            score.HasValue != MaximumScore.HasValue || score > MaximumScore)
            throw new ArgumentException("Enter a valid evaluator and a score within the configured maximum.");
        EvaluatorEmployeeId = evaluatorEmployeeId;
        ResultEnteredByUserId = enteredByUserId;
        Score = score;
        Remarks = Clean(remarks, 2000, "Remarks");
        Status = score is null ? CandidateAssessmentStatus.Completed :
            score >= PassingScore ? CandidateAssessmentStatus.Passed : CandidateAssessmentStatus.Failed;
        CompletedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Cancel(DateTime now)
    {
        if (Status != CandidateAssessmentStatus.Pending) throw new InvalidOperationException("Only pending assessments can be cancelled.");
        Status = CandidateAssessmentStatus.Cancelled;
        UpdatedAtUtc = now;
    }

    public void Reassign(Guid? employeeId)
    {
        if (Status != CandidateAssessmentStatus.Pending || employeeId == Guid.Empty)
            throw new InvalidOperationException("Only a pending assessment can be assigned to an eligible employee.");
        AssignedToEmployeeId = employeeId;
    }

    private static string? Clean(string? value, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        return text.Length <= maxLength ? text : throw new ArgumentException($"{field} must be {maxLength} characters or fewer.");
    }
}

public sealed class CandidateAssessmentAttachment
{
    private CandidateAssessmentAttachment() { }

    public CandidateAssessmentAttachment(Guid companyId, Guid assessmentId, Guid candidateId, Guid uploadedByUserId,
        string name, string contentType, long size, string storageKey, string checksum, DateTime uploadedAtUtc)
    {
        if (companyId == Guid.Empty || assessmentId == Guid.Empty || candidateId == Guid.Empty || uploadedByUserId == Guid.Empty)
            throw new ArgumentException("A company, assessment, candidate and uploader are required.");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 260 || string.IsNullOrWhiteSpace(contentType) ||
            contentType.Length > 150 || size <= 0 || string.IsNullOrWhiteSpace(storageKey) ||
            storageKey.Length > 300 || string.IsNullOrWhiteSpace(checksum) || checksum.Length > 64)
            throw new ArgumentException("The assessment attachment metadata is invalid.");
        CompanyId = companyId;
        AssessmentId = assessmentId;
        CandidateId = candidateId;
        UploadedByUserId = uploadedByUserId;
        Name = name;
        ContentType = contentType;
        Size = size;
        StorageKey = storageKey;
        Checksum = checksum;
        UploadedAtUtc = uploadedAtUtc;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid AssessmentId { get; private set; }
    public Guid CandidateId { get; private set; }
    public Guid UploadedByUserId { get; private set; }
    public string Name { get; private set; } = "";
    public string ContentType { get; private set; } = "";
    public long Size { get; private set; }
    public string StorageKey { get; private set; } = "";
    public string Checksum { get; private set; } = "";
    public DateTime UploadedAtUtc { get; private set; }
}

public sealed class CandidateVerification
{
    private CandidateVerification() { }

    public CandidateVerification(Guid companyId, Guid applicationId, Guid typeId, Guid responsibleVerifierId,
        Guid assignedByUserId, DateTime now)
    {
        if (companyId == Guid.Empty || applicationId == Guid.Empty || typeId == Guid.Empty ||
            responsibleVerifierId == Guid.Empty || assignedByUserId == Guid.Empty)
            throw new ArgumentException("A company, application, verification type, verifier and assigning user are required.");
        CompanyId = companyId;
        ApplicationId = applicationId;
        TypeId = typeId;
        ResponsibleVerifierId = responsibleVerifierId;
        AssignedByUserId = assignedByUserId;
        CreatedByUserId = assignedByUserId;
        CreatedAtUtc = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public Guid TypeId { get; private set; }
    public Guid ResponsibleVerifierId { get; private set; }
    public Guid AssignedByUserId { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public CandidateVerificationStatus Status { get; private set; } = CandidateVerificationStatus.Pending;
    public DateTime? ConsentObtainedAtUtc { get; private set; }
    public Guid? ConsentRecordedByUserId { get; private set; }
    public string? ConsentEvidence { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public string? Findings { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Update(CandidateVerificationStatus status, bool consentObtained, string? consentEvidence,
        string? findings, DateTime now, Guid actorUserId)
    {
        if (!Enum.IsDefined(status) || actorUserId == Guid.Empty)
            throw new ArgumentException("Choose a valid verification status.");
        if (Status is CandidateVerificationStatus.Verified or CandidateVerificationStatus.Concern or CandidateVerificationStatus.Cancelled)
            throw new InvalidOperationException("A closed verification cannot be changed.");
        if (Status == CandidateVerificationStatus.Pending &&
            status is not (CandidateVerificationStatus.Pending or CandidateVerificationStatus.InProgress or CandidateVerificationStatus.Cancelled) ||
            Status == CandidateVerificationStatus.InProgress &&
            status is not (CandidateVerificationStatus.InProgress or CandidateVerificationStatus.Verified or CandidateVerificationStatus.Concern or CandidateVerificationStatus.Cancelled))
            throw new InvalidOperationException("That verification status transition is not allowed.");
        if (consentObtained && ConsentObtainedAtUtc is null)
        {
            ConsentEvidence = Clean(consentEvidence, 500, "Consent evidence", true);
            ConsentObtainedAtUtc = now;
            ConsentRecordedByUserId = actorUserId;
        }
        if (!consentObtained && ConsentObtainedAtUtc is null && status is not (CandidateVerificationStatus.Pending or CandidateVerificationStatus.Cancelled))
            throw new InvalidOperationException("Record candidate consent before starting or completing verification.");
        if (consentObtained && ConsentObtainedAtUtc is null)
            throw new InvalidOperationException("Record the consent evidence.");
        if (status is CandidateVerificationStatus.InProgress or CandidateVerificationStatus.Verified or CandidateVerificationStatus.Concern &&
            ConsentObtainedAtUtc is null)
            throw new InvalidOperationException("Record candidate consent before starting or completing verification.");
        if (Status == CandidateVerificationStatus.Pending && status == CandidateVerificationStatus.InProgress) StartedAtUtc = now;
        if (status is CandidateVerificationStatus.Verified or CandidateVerificationStatus.Concern) CompletedAtUtc = now;
        Status = status;
        Findings = Clean(findings, 3000, "Findings");
        UpdatedAtUtc = now;
        UpdatedByUserId = actorUserId;
    }

    public void Reassign(Guid employeeId)
    {
        if (Status != CandidateVerificationStatus.Pending || employeeId == Guid.Empty)
            throw new InvalidOperationException("Only a pending verification can be reassigned to an eligible employee.");
        ResponsibleVerifierId = employeeId;
    }

    private static string? Clean(string? value, int maxLength, string field, bool required = false)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
            return required ? throw new ArgumentException($"{field} is required.") : null;
        return text.Length <= maxLength ? text : throw new ArgumentException($"{field} must be {maxLength} characters or fewer.");
    }
}

public sealed class CandidateVerificationAttachment
{
    private CandidateVerificationAttachment() { }

    public CandidateVerificationAttachment(Guid companyId, Guid verificationId, Guid candidateId, Guid uploadedByUserId,
        string name, string contentType, long size, string storageKey, string checksum, DateTime uploadedAtUtc)
    {
        if (companyId == Guid.Empty || verificationId == Guid.Empty || candidateId == Guid.Empty || uploadedByUserId == Guid.Empty)
            throw new ArgumentException("A company, verification, candidate and uploader are required.");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 260 || string.IsNullOrWhiteSpace(contentType) ||
            contentType.Length > 150 || size <= 0 || string.IsNullOrWhiteSpace(storageKey) ||
            storageKey.Length > 300 || string.IsNullOrWhiteSpace(checksum) || checksum.Length > 64)
            throw new ArgumentException("The verification attachment metadata is invalid.");
        CompanyId = companyId;
        VerificationId = verificationId;
        CandidateId = candidateId;
        UploadedByUserId = uploadedByUserId;
        Name = name;
        ContentType = contentType;
        Size = size;
        StorageKey = storageKey;
        Checksum = checksum;
        UploadedAtUtc = uploadedAtUtc;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid VerificationId { get; private set; }
    public Guid CandidateId { get; private set; }
    public Guid UploadedByUserId { get; private set; }
    public string Name { get; private set; } = "";
    public string ContentType { get; private set; } = "";
    public long Size { get; private set; }
    public string StorageKey { get; private set; } = "";
    public string Checksum { get; private set; } = "";
    public DateTime UploadedAtUtc { get; private set; }
}

public sealed record CandidateAssessmentRow(CandidateAssessment Assessment, JobApplication Application, Candidate Candidate, Vacancy Vacancy);
public sealed record CandidateVerificationRow(CandidateVerification Verification, JobApplication Application, Candidate Candidate, Vacancy Vacancy);
