using System.Text.Json;

namespace Recruitment.Domain;

public enum InterviewStatus { Scheduled = 1, Rescheduled, Cancelled, Completed }
public enum CandidateInterviewConfirmation { Pending = 1, Confirmed, Declined }
public enum InterviewAttendance { Pending = 1, Attended, NoShow }
public enum EvaluationRecommendation { StrongNo = 1, No, Mixed, Yes, StrongYes }
public enum InterviewEvaluationStatus { Draft = 1, Submitted }

public record InterviewCompetency(Guid Id, string Name, string? Description);
public record InterviewScorecardSnapshot(Guid TemplateId, string Name, InterviewCompetency[] Competencies);
public record InterviewRating(Guid CompetencyId, int Score, string? Comment);
public record InterviewEvaluationSnapshot(InterviewScorecardSnapshot Scorecard, InterviewRating[] Ratings);

public sealed class Interview
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private Interview() { }

    public Interview(Guid companyId, Guid applicationId, int round, Guid typeId, DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc, string timeZoneId, string? location, string? meetingUrl, string? instructions,
        InterviewScorecardSnapshot? scorecard, Guid actorId, DateTime now)
    {
        if (companyId == Guid.Empty || applicationId == Guid.Empty || typeId == Guid.Empty ||
            round is < 1 or > 10 || scorecard is { Competencies.Length: 0 })
            throw new ArgumentException("Choose a company, application, interview type, round and a scorecard with competencies.");
        CompanyId = companyId;
        ApplicationId = applicationId;
        Round = round;
        TypeId = typeId;
        SetSchedule(startsAtUtc, endsAtUtc, timeZoneId, location, meetingUrl, instructions);
        ScorecardJson = scorecard is null ? null : JsonSerializer.Serialize(scorecard, Json);
        CreatedAtUtc = now;
        CreatedByUserId = actorId;
        CandidateConfirmation = CandidateInterviewConfirmation.Pending;
        Attendance = InterviewAttendance.Pending;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public int Round { get; private set; }
    public Guid TypeId { get; private set; }
    public DateTimeOffset StartsAtUtc { get; private set; }
    public DateTimeOffset EndsAtUtc { get; private set; }
    public string TimeZoneId { get; private set; } = "";
    public string? Location { get; private set; }
    public string? MeetingUrl { get; private set; }
    public string? Instructions { get; private set; }
    public string? ScorecardJson { get; private set; }
    public InterviewStatus Status { get; private set; } = InterviewStatus.Scheduled;
    public CandidateInterviewConfirmation CandidateConfirmation { get; private set; }
    public InterviewAttendance Attendance { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public InterviewScorecardSnapshot? Scorecard() => ScorecardJson is null
        ? null : JsonSerializer.Deserialize<InterviewScorecardSnapshot>(ScorecardJson, Json);

    public void Reschedule(DateTimeOffset startsAtUtc, DateTimeOffset endsAtUtc, string timeZoneId,
        string? location, string? meetingUrl, string? instructions, Guid actorId)
    {
        if (Status is InterviewStatus.Cancelled or InterviewStatus.Completed)
            throw new InvalidOperationException("Cancelled or completed interviews cannot be rescheduled.");
        SetSchedule(startsAtUtc, endsAtUtc, timeZoneId, location, meetingUrl, instructions);
        Status = InterviewStatus.Rescheduled;
        CandidateConfirmation = CandidateInterviewConfirmation.Pending;
        UpdatedByUserId = actorId;
    }

    public void Cancel(Guid actorId)
    {
        if (Status is InterviewStatus.Cancelled or InterviewStatus.Completed)
            throw new InvalidOperationException("This interview cannot be cancelled.");
        Status = InterviewStatus.Cancelled;
        UpdatedByUserId = actorId;
    }

    public void Confirm(CandidateInterviewConfirmation confirmation, Guid actorId)
    {
        if (Status is InterviewStatus.Cancelled or InterviewStatus.Completed || !Enum.IsDefined(confirmation))
            throw new InvalidOperationException("Candidate confirmation cannot be changed for this interview.");
        CandidateConfirmation = confirmation;
        UpdatedByUserId = actorId;
    }

    public void RecordAttendance(InterviewAttendance attendance, Guid actorId)
    {
        if (Status is InterviewStatus.Cancelled or InterviewStatus.Completed || !Enum.IsDefined(attendance))
            throw new InvalidOperationException("Attendance cannot be changed for this interview.");
        Attendance = attendance;
        if (attendance is InterviewAttendance.Attended or InterviewAttendance.NoShow) Status = InterviewStatus.Completed;
        UpdatedByUserId = actorId;
    }

    public void RedactCandidateData(DateTime now)
    {
        Location = "Details removed";
        MeetingUrl = null;
        Instructions = null;
        UpdatedAtUtc = now;
    }

    private void SetSchedule(DateTimeOffset startsAt, DateTimeOffset endsAt, string timeZoneId,
        string? location, string? meetingUrl, string? instructions)
    {
        if (startsAt.Offset != TimeSpan.Zero || endsAt.Offset != TimeSpan.Zero || endsAt <= startsAt ||
            endsAt - startsAt > TimeSpan.FromHours(8))
            throw new ArgumentException("Interview times must be UTC, end after the start, and last no more than eight hours.");
        var zone = timeZoneId?.Trim();
        if (string.IsNullOrEmpty(zone) || zone.Length > 100)
            throw new ArgumentException("A valid company time zone is required.");
        location = Vacancy.Text(location, 300, "Interview location");
        meetingUrl = Vacancy.Text(meetingUrl, 1000, "Meeting URL");
        if ((location is null) == (meetingUrl is null))
            throw new ArgumentException("Provide either an interview location or an online meeting URL.");
        if (meetingUrl is not null && (!Uri.TryCreate(meetingUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo)))
            throw new ArgumentException("Meeting URLs must use HTTPS and cannot contain embedded credentials.");
        StartsAtUtc = startsAt;
        EndsAtUtc = endsAt;
        TimeZoneId = zone;
        Location = location;
        MeetingUrl = meetingUrl;
        Instructions = Vacancy.Text(instructions, 2000, "Interview instructions");
    }
}

public sealed record InterviewParticipant(Guid CompanyId, Guid InterviewId, Guid EmployeeId);
public sealed record InterviewHistory(Guid Id, Guid CompanyId, Guid InterviewId, string Action, string? Note,
    Guid ActorId, DateTime OccurredAtUtc);

public sealed class InterviewScorecardTemplate(Guid companyId, Guid typeId)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; } = companyId != Guid.Empty ? companyId : throw new ArgumentException("A company is required.");
    public string Name { get; private set; } = "";
    public Guid TypeId { get; private set; } = typeId != Guid.Empty ? typeId : throw new ArgumentException("An interview type is required.");
    public string CompetenciesJson { get; private set; } = "[]";
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public InterviewCompetency[] Competencies() => JsonSerializer.Deserialize<InterviewCompetency[]>(CompetenciesJson, Json)!;

    public void Configure(string name, Guid typeId, InterviewCompetency[] competencies, bool active)
    {
        name = name?.Trim() ?? "";
        if (name.Length is < 1 or > 100 || typeId == Guid.Empty || competencies.Length is < 1 or > 20 ||
            competencies.Any(item => item is null || item.Id == Guid.Empty) ||
            competencies.Select(item => item.Id).Distinct().Count() != competencies.Length)
            throw new ArgumentException("Enter a name and interview type, and provide 1 to 20 distinct competencies.");
        var cleaned = competencies.Select(item => new InterviewCompetency(item.Id,
            Vacancy.Text(item.Name, 120, "Competency", true)!, Vacancy.Text(item.Description, 500, "Competency description"))).ToArray();
        Name = name;
        TypeId = typeId;
        CompetenciesJson = JsonSerializer.Serialize(cleaned, Json);
        IsActive = active;
    }

    public InterviewScorecardSnapshot Snapshot() => new(Id, Name, Competencies());
}

public sealed class InterviewEvaluation
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private InterviewEvaluation() { }

    public InterviewEvaluation(Guid companyId, Guid interviewId, Guid evaluatorEmployeeId,
        InterviewScorecardSnapshot scorecard, DateTime now)
    {
        if (companyId == Guid.Empty || interviewId == Guid.Empty || evaluatorEmployeeId == Guid.Empty ||
            scorecard.TemplateId == Guid.Empty || scorecard.Competencies.Length == 0)
            throw new ArgumentException("An evaluator and interview scorecard are required.");
        CompanyId = companyId;
        InterviewId = interviewId;
        EvaluatorEmployeeId = evaluatorEmployeeId;
        ScorecardJson = JsonSerializer.Serialize(scorecard, Json);
        RatingsJson = "[]";
        CreatedAtUtc = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid InterviewId { get; private set; }
    public Guid EvaluatorEmployeeId { get; private set; }
    public string ScorecardJson { get; private set; } = "{}";
    public string RatingsJson { get; private set; } = "[]";
    public string? Summary { get; private set; }
    public EvaluationRecommendation? Recommendation { get; private set; }
    public InterviewEvaluationStatus Status { get; private set; } = InterviewEvaluationStatus.Draft;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? SubmittedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public InterviewScorecardSnapshot Scorecard() => JsonSerializer.Deserialize<InterviewScorecardSnapshot>(ScorecardJson, Json)!;
    public InterviewRating[] Ratings() => JsonSerializer.Deserialize<InterviewRating[]>(RatingsJson, Json)!;

    public void Save(InterviewRating[] ratings, string? summary, EvaluationRecommendation? recommendation, bool submit, DateTime now)
    {
        if (Status == InterviewEvaluationStatus.Submitted)
            throw new InvalidOperationException("Submitted evaluations are immutable.");
        var competencies = Scorecard().Competencies;
        if (ratings.Length > competencies.Length || ratings.Any(rating => rating is null ||
                competencies.All(item => item.Id != rating.CompetencyId) || rating.Score is < 1 or > 5) ||
            ratings.Select(rating => rating.CompetencyId).Distinct().Count() != ratings.Length ||
            summary?.Trim().Length > 2000 || recommendation.HasValue && !Enum.IsDefined(recommendation.Value))
            throw new ArgumentException("Check ratings, summary and recommendation against the interview scorecard.");
        var cleaned = ratings.Select(rating => new InterviewRating(rating.CompetencyId, rating.Score,
            Vacancy.Text(rating.Comment, 1000, "Rating comment"))).ToArray();
        if (submit && (cleaned.Length != competencies.Length || recommendation is null))
            throw new ArgumentException("Rate every competency and select a recommendation before submitting.");
        RatingsJson = JsonSerializer.Serialize(cleaned, Json);
        Summary = Vacancy.Text(summary, 2000, "Evaluation summary");
        Recommendation = recommendation;
        if (submit)
        {
            Status = InterviewEvaluationStatus.Submitted;
            SubmittedAtUtc = now;
        }
    }

    public void RedactCandidateData()
    {
        RatingsJson = JsonSerializer.Serialize(Ratings().Select(rating => rating with { Comment = null }).ToArray(), Json);
        Summary = null;
    }
}
