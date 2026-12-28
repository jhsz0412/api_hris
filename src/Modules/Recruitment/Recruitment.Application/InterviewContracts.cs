using Recruitment.Domain;

namespace Recruitment.Application;

public record InterviewFilter(DateOnly? From, DateOnly? To, InterviewStatus? Status, int Offset);
public record InterviewScheduleInput(Guid ApplicationId, int Round, Guid TypeId, DateTime StartsAtLocal,
    DateTime EndsAtLocal, Guid[]? InterviewerIds, string? Location, string? MeetingUrl, string? Instructions,
    Guid? ScorecardTemplateId);
public record InterviewChangeInput(DateTime StartsAtLocal, DateTime EndsAtLocal, string? Location,
    string? MeetingUrl, string? Instructions, byte[]? RowVersion);
public record InterviewConfirmationInput(CandidateInterviewConfirmation Confirmation, byte[]? RowVersion);
public record InterviewAttendanceInput(InterviewAttendance Attendance, byte[]? RowVersion);
public record InterviewCancelInput(string? Reason, byte[]? RowVersion);
public record ScorecardTemplateInput(string? Name, Guid TypeId, InterviewCompetency[]? Competencies, bool IsActive, byte[]? RowVersion);
public record ScorecardTemplateDto(Guid Id, string Name, Guid TypeId, InterviewCompetency[] Competencies,
    bool IsActive, byte[] RowVersion);
public record InterviewEvaluationInput(InterviewRating[]? Ratings, string? Summary,
    EvaluationRecommendation? Recommendation, bool Submit, byte[]? RowVersion);
public record InterviewOption(Guid Id, string Name);
public record InterviewApplicationOption(Guid Id, string Number, string CandidateName, string VacancyTitle, string Stage);
public record InterviewOptions(InterviewOption[] Types, InterviewOption[] Interviewers, ScorecardTemplateDto[] Scorecards,
    InterviewApplicationOption[] Applications,
    string TimeZoneId, bool CanManageCompany);
public record InterviewRow(Interview Interview, JobApplication Application, Candidate Candidate, Vacancy Vacancy, Guid[] ParticipantIds);
public record InterviewSummary(Guid Id, Guid ApplicationId, string ApplicationNumber, string CandidateName,
    Guid VacancyId, string VacancyTitle, int Round, Guid TypeId, string TypeName, DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc, string TimeZoneId, string? Location, string? MeetingUrl, string? Instructions,
    string Status, string CandidateConfirmation, string Attendance, InterviewOption[] Interviewers, byte[] RowVersion);
public record InterviewEvaluationDto(Guid Id, Guid EvaluatorId, string EvaluatorName, string Status,
    EvaluationRecommendation? Recommendation, string? Summary, InterviewRating[] Ratings,
    DateTime? SubmittedAtUtc, byte[] RowVersion);
public record InterviewDetail(InterviewSummary Interview, InterviewScorecardSnapshot? Scorecard,
    InterviewEvaluationDto[] Evaluations, InterviewHistory[] History);
public record InterviewListItem(InterviewSummary Interview, bool HasEvaluation);

public interface IInterviewAvailability
{
    Task<string[]> ConflictsAsync(Guid company, Guid[] interviewers, DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc, string timeZoneId, CancellationToken ct);
}

public interface IInterviewRepository
{
    Task<InterviewRow[]> ListAsync(Guid company, Guid? interviewer, DateTimeOffset? from, DateTimeOffset? until,
        InterviewStatus? status, int offset, CancellationToken ct);
    Task<InterviewRow?> DetailAsync(Guid company, Guid id, CancellationToken ct);
    Task<Interview?> LoadAsync(Guid company, Guid id, CancellationToken ct);
    Task<InterviewScorecardTemplate[]> TemplatesAsync(Guid company, bool activeOnly, CancellationToken ct);
    Task<InterviewScorecardTemplate?> TemplateAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<InterviewEvaluation?> EvaluationAsync(Guid company, Guid interview, Guid evaluator, bool track, CancellationToken ct);
    Task<InterviewEvaluation[]> EvaluationsAsync(Guid company, Guid interview, CancellationToken ct);
    Task<InterviewSelectionEvaluation[]> SelectionEvaluationsAsync(Guid company, Guid[] applicationIds, CancellationToken ct);
    Task<InterviewSelectionRow[]> SelectionInterviewsAsync(Guid company, Guid[] applicationIds, CancellationToken ct);
    Task<InterviewHistory[]> HistoryAsync(Guid company, Guid interview, CancellationToken ct);
    Task<Guid[]> ParticipantsAsync(Guid company, Guid interview, CancellationToken ct);
    Task<bool> HasRoundAsync(Guid company, Guid application, int round, CancellationToken ct);
    Task<bool> HasConflictAsync(Guid company, Guid[] interviewers, DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc, Guid? exceptInterview, CancellationToken ct);
    void Add(Interview interview);
    void Add(InterviewParticipant participant);
    void Add(InterviewHistory history);
    void Add(ApplicantCommunication communication);
    void Add(InterviewEvaluation evaluation);
    void Add(InterviewScorecardTemplate template);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}
