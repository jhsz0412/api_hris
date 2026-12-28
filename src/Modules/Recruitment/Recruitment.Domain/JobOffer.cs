namespace Recruitment.Domain;

public enum JobOfferStatus
{
    Draft = 1, PendingApproval, Approved, Issued, Accepted, Declined, Expired, Withdrawn, Superseded
}

public sealed class JobOffer
{
    private JobOffer() { }

    public JobOffer(Guid companyId, Guid applicationId, Guid candidateId, Guid vacancyId, Guid actorUserId, DateTime now)
    {
        if (companyId == Guid.Empty || applicationId == Guid.Empty || candidateId == Guid.Empty ||
            vacancyId == Guid.Empty || actorUserId == Guid.Empty)
            throw new ArgumentException("A company, application, candidate, vacancy and actor are required.");
        CompanyId = companyId;
        ApplicationId = applicationId;
        CandidateId = candidateId;
        VacancyId = vacancyId;
        CreatedByUserId = actorUserId;
        CreatedAtUtc = now;
        Number = $"OFR-{now:yyyyMMdd}-{Id.ToString("N")[..12].ToUpperInvariant()}";
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public Guid CandidateId { get; private set; }
    public Guid VacancyId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid PositionId { get; private set; }
    public Guid EmploymentTypeId { get; private set; }
    public Guid? WorkLocationId { get; private set; }
    public string Number { get; private set; } = "";
    public int Version { get; private set; } = 1;
    public DateOnly ProposedStartDate { get; private set; }
    public decimal Compensation { get; private set; }
    public string Currency { get; private set; } = "";
    public string BenefitsSummary { get; private set; } = "";
    public string Terms { get; private set; } = "";
    public DateOnly ValidThrough { get; private set; }
    public DateTime? IssuedAtUtc { get; private set; }
    public DateTime? RespondedAtUtc { get; private set; }
    public JobOfferStatus Status { get; private set; } = JobOfferStatus.Draft;
    public Guid? DeclineReasonId { get; private set; }
    public string? DocumentStorageKey { get; private set; }
    public string? DocumentChecksum { get; private set; }
    public Guid? ApprovalRequestId { get; private set; }
    public int? ApprovalWorkflowVersion { get; private set; }
    public Guid? SubmissionKey { get; private set; }
    public Guid? SubmittedByUserId { get; private set; }
    public Guid? ApprovalApplicantEmployeeId { get; private set; }
    public string? LastApprovalError { get; private set; }
    public DateTime? NextAttemptUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public bool HeadcountReserved { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool ReservesHeadcount => HeadcountReserved;

    public void RedactCandidateData()
    {
        BenefitsSummary = "[redacted]";
        Terms = "[redacted]";
        DocumentStorageKey = null;
        DocumentChecksum = null;
    }

    public void MarkHeadcountReserved()
    {
        if (HeadcountReserved) throw new InvalidOperationException("The offer already holds its vacancy reservation.");
        HeadcountReserved = true;
    }

    public void ReleaseHeadcountReservation()
    {
        if (!HeadcountReserved) throw new InvalidOperationException("The offer does not hold a vacancy reservation.");
        HeadcountReserved = false;
    }

    public bool TransferHeadcountReservation()
    {
        var reserved = HeadcountReserved;
        HeadcountReserved = false;
        return reserved;
    }

    public void CompleteHiring(DateTime now, Guid actorUserId)
    {
        if (Status != JobOfferStatus.Accepted || !HeadcountReserved || actorUserId == Guid.Empty)
            throw new InvalidOperationException("An accepted offer with a reserved vacancy slot is required to complete hiring.");
        HeadcountReserved = false;
        UpdatedAtUtc = now;
        UpdatedByUserId = actorUserId;
    }

    public void SetVersion(int version)
    {
        if (version < 1 || Status != JobOfferStatus.Draft) throw new ArgumentOutOfRangeException(nameof(version));
        Version = version;
    }

    public void Configure(Guid departmentId, Guid positionId, Guid employmentTypeId, Guid? workLocationId,
        DateOnly proposedStartDate, decimal compensation, string? currency, string? benefitsSummary,
        string? terms, DateOnly validThrough, DateOnly today, DateTime now, Guid actorUserId)
    {
        if (Status != JobOfferStatus.Draft ||
            departmentId == Guid.Empty || positionId == Guid.Empty || employmentTypeId == Guid.Empty ||
            proposedStartDate < today || validThrough < today || validThrough < proposedStartDate ||
            compensation < 0 || compensation > 9999999999999999.99m ||
            decimal.Round(compensation, 2) != compensation || actorUserId == Guid.Empty)
            throw new ArgumentException("Offer terms or editable offer state are invalid.");
        var code = currency?.Trim().ToUpperInvariant();
        if (code is not { Length: 3 } || code.Any(character => !char.IsAsciiLetter(character)))
            throw new ArgumentException("Enter a three-letter offer currency.");
        DepartmentId = departmentId;
        PositionId = positionId;
        EmploymentTypeId = employmentTypeId;
        WorkLocationId = workLocationId;
        ProposedStartDate = proposedStartDate;
        Compensation = compensation;
        Currency = code;
        BenefitsSummary = Clean(benefitsSummary, 3000, "benefits summary", false);
        Terms = Clean(terms, 5000, "offer terms", true);
        ValidThrough = validThrough;
        Status = JobOfferStatus.Draft;
        ApprovalRequestId = null;
        ApprovalWorkflowVersion = null;
        SubmissionKey = null;
        NextAttemptUtc = null;
        AttemptCount = 0;
        UpdatedByUserId = actorUserId;
        UpdatedAtUtc = now;
    }

    public void SubmitForApproval(Guid key, bool required, Guid actorUserId, Guid? actorEmployeeId, DateTime now)
    {
        if (Status != JobOfferStatus.Draft || key == Guid.Empty || actorUserId == Guid.Empty)
            throw new InvalidOperationException("Only a draft offer can be submitted.");
        if (required && (!actorEmployeeId.HasValue || actorEmployeeId.Value == Guid.Empty))
            throw new InvalidOperationException("An active company employment is required to submit this offer for approval.");
        SubmissionKey = required ? key : null;
        SubmittedByUserId = required ? actorUserId : null;
        ApprovalApplicantEmployeeId = required ? actorEmployeeId : null;
        ApprovalRequestId = null;
        ApprovalWorkflowVersion = null;
        LastApprovalError = null;
        Status = required ? JobOfferStatus.PendingApproval : JobOfferStatus.Approved;
        NextAttemptUtc = required ? now : null;
        UpdatedByUserId = actorUserId;
        UpdatedAtUtc = now;
    }

    public void AttachApproval(Guid requestId, int workflowVersion)
    {
        if (Status != JobOfferStatus.PendingApproval || requestId == Guid.Empty || workflowVersion < 1)
            throw new InvalidOperationException("This offer has no pending approval cycle.");
        if (ApprovalRequestId.HasValue && ApprovalRequestId != requestId)
            throw new InvalidOperationException("The offer approval cycle changed.");
        ApprovalRequestId = requestId;
        ApprovalWorkflowVersion = workflowVersion;
        NextAttemptUtc = null;
    }

    public void CompleteApproval(Guid requestId, bool approved, bool cancelled)
    {
        if (Status != JobOfferStatus.PendingApproval || ApprovalRequestId != requestId)
            throw new InvalidOperationException("The offer approval cycle does not match.");
        Status = cancelled ? JobOfferStatus.Withdrawn : approved ? JobOfferStatus.Approved : JobOfferStatus.Draft;
        if (!approved)
        {
            SubmissionKey = null;
            ApprovalRequestId = null;
            ApprovalWorkflowVersion = null;
            SubmittedByUserId = null;
            ApprovalApplicantEmployeeId = null;
        }
        LastApprovalError = null;
        NextAttemptUtc = null;
    }

    public void ApprovalUnavailable(string message, DateTime now)
    {
        if (Status != JobOfferStatus.PendingApproval || ApprovalRequestId.HasValue)
            throw new InvalidOperationException("The offer approval request is already in progress.");
        Status = JobOfferStatus.Draft;
        SubmissionKey = null;
        SubmittedByUserId = null;
        ApprovalApplicantEmployeeId = null;
        NextAttemptUtc = null;
        AttemptCount = 0;
        LastApprovalError = message.Trim().Length <= 500 ? message.Trim() : message.Trim()[..500];
        UpdatedAtUtc = now;
    }

    public void Issue(DateOnly today, DateTime now, Guid actorUserId, string? documentKey = null, string? checksum = null)
    {
        if (Status != JobOfferStatus.Approved || ValidThrough < today || actorUserId == Guid.Empty)
            throw new InvalidOperationException("Only an approved, valid offer can be issued.");
        if ((documentKey is null) != (checksum is null) ||
            documentKey is { Length: > 300 } || checksum is { Length: > 64 })
            throw new ArgumentException("Offer document metadata is invalid.");
        DocumentStorageKey = documentKey;
        DocumentChecksum = checksum;
        Status = JobOfferStatus.Issued;
        IssuedAtUtc = now;
        UpdatedAtUtc = now;
        UpdatedByUserId = actorUserId;
    }

    public void Respond(bool accept, Guid? declineReasonId, DateOnly today, DateTime now)
    {
        if (Status != JobOfferStatus.Issued)
            throw new InvalidOperationException("Only an issued offer can receive a response.");
        if (ValidThrough < today)
            throw new InvalidOperationException("This offer has expired.");
        if (accept && declineReasonId.HasValue || !accept && (declineReasonId is null || declineReasonId == Guid.Empty))
            throw new ArgumentException("Choose a valid decline reason when declining the offer.");
        Status = accept ? JobOfferStatus.Accepted : JobOfferStatus.Declined;
        DeclineReasonId = accept ? null : declineReasonId;
        RespondedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Expire(DateOnly today, DateTime now)
    {
        if (Status != JobOfferStatus.Issued || ValidThrough >= today)
            throw new InvalidOperationException("Only an expired issued offer can be expired.");
        Status = JobOfferStatus.Expired;
        RespondedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Withdraw(DateTime now, Guid actorUserId)
    {
        if (Status is not (JobOfferStatus.Draft or JobOfferStatus.Approved or JobOfferStatus.Issued or JobOfferStatus.PendingApproval) ||
            actorUserId == Guid.Empty)
            throw new InvalidOperationException("This offer can no longer be withdrawn.");
        Status = JobOfferStatus.Withdrawn;
        UpdatedAtUtc = now;
        UpdatedByUserId = actorUserId;
        NextAttemptUtc = null;
    }

    public void Amend(DateTime now, Guid actorUserId)
    {
        if (Status is not (JobOfferStatus.Approved or JobOfferStatus.Issued or JobOfferStatus.Withdrawn) ||
            actorUserId == Guid.Empty)
            throw new InvalidOperationException("This offer cannot be amended in its current state.");
        Status = JobOfferStatus.Superseded;
        UpdatedAtUtc = now;
        UpdatedByUserId = actorUserId;
    }

    public void ScheduleRetry(DateTime now)
    {
        if (Status != JobOfferStatus.PendingApproval || ApprovalRequestId.HasValue)
            throw new InvalidOperationException("Only an unsubmitted offer approval can be retried.");
        AttemptCount = Math.Min(AttemptCount + 1, 10);
        NextAttemptUtc = now.AddSeconds(Math.Min(15 * (1 << AttemptCount), 600));
    }

    private static string Clean(string? value, int maxLength, string label, bool required)
    {
        var text = value?.Trim() ?? "";
        if (text.Length > maxLength || required && text.Length == 0)
            throw new ArgumentException($"Provide {label} within {maxLength} characters.");
        return text;
    }
}

public sealed record JobOfferHistory(Guid Id, Guid CompanyId, Guid OfferId, int Version, string Action,
    JobOfferStatus Status, DateOnly ProposedStartDate, decimal Compensation, string Currency,
    DateOnly ValidThrough, string? Note, Guid? ActorUserId, DateTime OccurredAtUtc);

public sealed record JobOfferOutcomeReceipt(Guid CompanyId, Guid EventId, Guid OfferId, DateTime ReceivedAtUtc);

public sealed record JobOfferRow(JobOffer Offer, JobApplication Application, Candidate Candidate, Vacancy Vacancy,
    ManpowerRequest ManpowerRequest);

public sealed record JobOfferApplicant(Guid CompanyId, Guid OfferId, Guid CandidateId, Guid? ApplicationId);
