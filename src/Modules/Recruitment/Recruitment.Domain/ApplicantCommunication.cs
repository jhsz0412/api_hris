namespace Recruitment.Domain;

public enum ApplicantCommunicationType
{
    ApplicationReceived = 1,
    ApplicationStageUpdated,
    ApplicationClosed,
    InterviewScheduled,
    InterviewRescheduled,
    InterviewCancelled
}

public sealed class ApplicantCommunication
{
    private ApplicantCommunication() { }

    public ApplicantCommunication(Guid companyId, Guid candidateId, Guid applicationId, Guid? interviewId,
        ApplicantCommunicationType type, string? stageCode, DateTime? interviewStartsAtUtc, DateTime now)
    {
        if (companyId == Guid.Empty || candidateId == Guid.Empty || applicationId == Guid.Empty ||
            interviewId == Guid.Empty || !Enum.IsDefined(type) || now.Kind != DateTimeKind.Utc ||
            ((type is ApplicantCommunicationType.ApplicationReceived or ApplicantCommunicationType.ApplicationStageUpdated or ApplicantCommunicationType.ApplicationClosed)
                ? interviewId.HasValue || interviewStartsAtUtc.HasValue
                : !interviewId.HasValue || interviewStartsAtUtc is not { Kind: DateTimeKind.Utc }))
            throw new ArgumentException("A company, candidate, application, valid communication type, and matching interview reference are required.");
        if (type == ApplicantCommunicationType.ApplicationStageUpdated &&
            (string.IsNullOrWhiteSpace(stageCode) || stageCode.Length > 30))
            throw new ArgumentException("A valid application stage is required for a stage update.");

        CompanyId = companyId;
        CandidateId = candidateId;
        ApplicationId = applicationId;
        InterviewId = interviewId;
        InterviewStartsAtUtc = interviewStartsAtUtc;
        Type = type;
        StageCode = stageCode;
        CreatedAtUtc = now;
        NextAttemptAtUtc = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid CandidateId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public Guid? InterviewId { get; private set; }
    public DateTime? InterviewStartsAtUtc { get; private set; }
    public ApplicantCommunicationType Type { get; private set; }
    public string? StageCode { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime NextAttemptAtUtc { get; private set; }
    public DateTime? LeaseUntilUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }
    public DateTime? SuppressedAtUtc { get; private set; }
    public DateTime? FailedAtUtc { get; private set; }
    public int Attempts { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool IsPending => SentAtUtc is null && SuppressedAtUtc is null && FailedAtUtc is null;

    public bool TryLease(DateTime now, DateTime leaseUntil)
    {
        if (!IsPending || NextAttemptAtUtc > now || LeaseUntilUtc > now) return false;
        LeaseUntilUtc = leaseUntil;
        return true;
    }

    public void MarkSent(DateTime now)
    {
        if (!IsPending) return;
        SentAtUtc = now;
        LeaseUntilUtc = null;
    }

    public void Suppress(DateTime now)
    {
        if (!IsPending) return;
        SuppressedAtUtc = now;
        LeaseUntilUtc = null;
    }

    public void Retry(DateTime now, int maximumAttempts)
    {
        if (!IsPending) return;
        Attempts++;
        LeaseUntilUtc = null;
        if (Attempts >= maximumAttempts)
        {
            FailedAtUtc = now;
            return;
        }
        var minutes = Math.Min(360, 1 << Math.Min(Attempts, 8));
        NextAttemptAtUtc = now.AddMinutes(minutes);
    }
}
