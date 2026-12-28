namespace Recruitment.Domain;

public enum CandidateSelectionRole { Primary = 1, Alternate }
public enum CandidateSelectionRecommendation { Recommend = 1, DoNotRecommend, NeedsDiscussion }
public enum CandidateSelectionStatus { Draft = 1, Alternate, PendingApproval, Approved, Rejected, Cancelled, Unavailable }

public sealed class CandidateSelection
{
    private CandidateSelection() { }

    public CandidateSelection(Guid companyId, Guid applicationId, Guid actorUserId, DateTime now)
    {
        if (companyId == Guid.Empty || applicationId == Guid.Empty || actorUserId == Guid.Empty)
            throw new ArgumentException("A company, application and actor are required.");
        CompanyId = companyId;
        ApplicationId = applicationId;
        CreatedByUserId = actorUserId;
        CreatedAtUtc = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public CandidateSelectionRole Role { get; private set; }
    public CandidateSelectionRecommendation RecruiterRecommendation { get; private set; }
    public CandidateSelectionRecommendation HiringManagerRecommendation { get; private set; }
    public string Justification { get; private set; } = "";
    public DateOnly? ProposedStartDate { get; private set; }
    public decimal? ProposedCompensation { get; private set; }
    public string? Currency { get; private set; }
    public CandidateSelectionStatus Status { get; private set; } = CandidateSelectionStatus.Draft;
    public Guid? SubmittedByUserId { get; private set; }
    public Guid? ApplicantEmployeeId { get; private set; }
    public Guid? SubmissionKey { get; private set; }
    public Guid? ApprovalRequestId { get; private set; }
    public int? ApprovalWorkflowVersion { get; private set; }
    public string? LastApprovalError { get; private set; }
    public DateTime? NextAttemptUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Configure(CandidateSelectionRole role, CandidateSelectionRecommendation recruiterRecommendation,
        CandidateSelectionRecommendation hiringManagerRecommendation, string? justification, DateOnly? proposedStartDate,
        decimal? proposedCompensation, string? currency, Guid actorUserId, DateTime now)
    {
        if (Status is CandidateSelectionStatus.PendingApproval or CandidateSelectionStatus.Approved)
            throw new InvalidOperationException("Pending or approved selections cannot be edited.");
        if (!Enum.IsDefined(role) || !Enum.IsDefined(recruiterRecommendation) || !Enum.IsDefined(hiringManagerRecommendation) ||
            actorUserId == Guid.Empty || proposedCompensation is < 0 or > 9999999999999999.99m)
            throw new ArgumentException("Choose valid recommendations and proposed terms.");
        var reason = justification?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 3000)
            throw new ArgumentException("Provide a selection justification of 1 to 3000 characters.");
        string? code = null;
        if (proposedCompensation.HasValue)
        {
            code = currency?.Trim().ToUpperInvariant();
            if (code is not { Length: 3 } || code.Any(character => !char.IsAsciiLetter(character)) ||
                decimal.Round(proposedCompensation.Value, 2) != proposedCompensation.Value)
                throw new ArgumentException("Enter a proposed compensation amount with a three-letter currency code.");
        }
        else if (!string.IsNullOrWhiteSpace(currency))
            throw new ArgumentException("A currency requires a proposed compensation amount.");
        Role = role;
        RecruiterRecommendation = recruiterRecommendation;
        HiringManagerRecommendation = hiringManagerRecommendation;
        Justification = reason;
        ProposedStartDate = proposedStartDate;
        ProposedCompensation = proposedCompensation;
        Currency = code;
        Status = role == CandidateSelectionRole.Alternate ? CandidateSelectionStatus.Alternate : CandidateSelectionStatus.Draft;
        SubmittedByUserId = null;
        ApplicantEmployeeId = null;
        SubmissionKey = null;
        ApprovalRequestId = null;
        ApprovalWorkflowVersion = null;
        LastApprovalError = null;
        NextAttemptUtc = null;
        AttemptCount = 0;
        CompletedAtUtc = null;
        UpdatedByUserId = actorUserId;
        UpdatedAtUtc = now;
    }

    public void Submit(Guid submissionKey, Guid applicantEmployeeId, Guid actorUserId, bool requiresApproval, DateTime now)
    {
        if (Role != CandidateSelectionRole.Primary || Status is not (CandidateSelectionStatus.Draft or CandidateSelectionStatus.Rejected) ||
            submissionKey == Guid.Empty || applicantEmployeeId == Guid.Empty || actorUserId == Guid.Empty)
            throw new InvalidOperationException("Only a draft primary recommendation can be submitted.");
        SubmittedByUserId = actorUserId;
        ApplicantEmployeeId = applicantEmployeeId;
        SubmissionKey = submissionKey;
        ApprovalRequestId = null;
        ApprovalWorkflowVersion = null;
        LastApprovalError = null;
        AttemptCount = 0;
        CompletedAtUtc = requiresApproval ? null : now;
        Status = requiresApproval ? CandidateSelectionStatus.PendingApproval : CandidateSelectionStatus.Approved;
        NextAttemptUtc = requiresApproval ? now : null;
        UpdatedByUserId = actorUserId;
        UpdatedAtUtc = now;
    }

    public void AttachApproval(Guid requestId, int workflowVersion)
    {
        if (Status != CandidateSelectionStatus.PendingApproval || requestId == Guid.Empty || workflowVersion < 1)
            throw new InvalidOperationException("This selection has no pending approval cycle.");
        if (ApprovalRequestId is Guid existing && existing != requestId)
            throw new InvalidOperationException("The selection approval cycle changed.");
        ApprovalRequestId = requestId;
        ApprovalWorkflowVersion = workflowVersion;
        NextAttemptUtc = null;
    }

    public void ScheduleRetry(DateTime now)
    {
        if (Status != CandidateSelectionStatus.PendingApproval || ApprovalRequestId.HasValue)
            throw new InvalidOperationException("Only an unsubmitted approval cycle can be retried.");
        AttemptCount = Math.Min(AttemptCount + 1, 10);
        NextAttemptUtc = now.AddSeconds(Math.Min(15 * (1 << AttemptCount), 600));
    }

    public void ApprovalUnavailable(string message, Guid actorUserId, DateTime now)
    {
        if (Status != CandidateSelectionStatus.PendingApproval || ApprovalRequestId.HasValue)
            throw new InvalidOperationException("The selection approval request is already in progress.");
        Status = CandidateSelectionStatus.Draft;
        ApplicantEmployeeId = null;
        SubmissionKey = null;
        NextAttemptUtc = null;
        LastApprovalError = Clean(message, 500);
        UpdatedByUserId = actorUserId;
        UpdatedAtUtc = now;
    }

    public void CompleteApproval(Guid requestId, bool approved, bool cancelled, DateTime occurredAtUtc)
    {
        if (Status != CandidateSelectionStatus.PendingApproval || ApprovalRequestId != requestId)
            throw new InvalidOperationException("The selection approval cycle does not match.");
        Status = cancelled ? CandidateSelectionStatus.Cancelled :
            approved ? CandidateSelectionStatus.Approved : CandidateSelectionStatus.Rejected;
        CompletedAtUtc = occurredAtUtc;
        NextAttemptUtc = null;
        AttemptCount = 0;
    }

    public void MarkUnavailable(Guid requestId, string reason, DateTime now)
    {
        if (Status != CandidateSelectionStatus.PendingApproval || ApprovalRequestId != requestId)
            throw new InvalidOperationException("Only a pending selection can be marked unavailable.");
        Status = CandidateSelectionStatus.Unavailable;
        LastApprovalError = Clean(reason, 500);
        CompletedAtUtc = now;
        NextAttemptUtc = null;
    }

    public void CheckVersion(byte[]? version)
    {
        if (version is not { Length: 8 } || !RowVersion.SequenceEqual(version))
            throw new InvalidOperationException("Selection changed. Reload and try again.");
    }

    private static string Clean(string? value, int maxLength) =>
        value?.Trim() is { Length: > 0 } text && text.Length <= maxLength
            ? text : throw new ArgumentException($"Enter text of 1 to {maxLength} characters.");
}

public sealed record CandidateSelectionHistory(Guid Id, Guid CompanyId, Guid SelectionId, Guid ApplicationId,
    string Action, CandidateSelectionRole Role, CandidateSelectionStatus Status,
    CandidateSelectionRecommendation RecruiterRecommendation, CandidateSelectionRecommendation HiringManagerRecommendation,
    string Justification, DateOnly? ProposedStartDate, decimal? ProposedCompensation, string? Currency,
    string? Note, Guid? ActorUserId, Guid? ApprovalRequestId, DateTime OccurredAtUtc);

public sealed record CandidateSelectionOutcomeReceipt(Guid CompanyId, Guid EventId, Guid SelectionId, DateTime ReceivedAtUtc);

public sealed record SelectionApplicantRow(JobApplication Application, Candidate Candidate, Vacancy Vacancy,
    ManpowerRequest ManpowerRequest);

public sealed record SelectionVacancyRow(Vacancy Vacancy, ManpowerRequest ManpowerRequest);

public sealed record CandidateSelectionRow(CandidateSelection Selection, SelectionApplicantRow Applicant);

public sealed record CandidateSelectionApprovalQueueItem(Guid CompanyId, Guid SelectionId);

public sealed record InterviewSelectionEvaluation(Guid ApplicationId, EvaluationRecommendation Recommendation, decimal AverageRating);
public sealed record InterviewSelectionRow(Guid ApplicationId, InterviewStatus Status);
