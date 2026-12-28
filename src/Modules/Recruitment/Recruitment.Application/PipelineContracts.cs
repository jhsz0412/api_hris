using Recruitment.Domain;

namespace Recruitment.Application;

public record PipelineFilter(Guid? VacancyId, Guid? RecruiterId, Guid? StageId, Guid? SourceId,
    DateOnly? From, DateOnly? To, bool IncludeClosed, int Offset);
public record PipelineApplicationRow(JobApplication Application, Candidate Candidate, Vacancy Vacancy);
public record PipelineRow(Guid Id, string Number, Guid CandidateId, string CandidateName, Guid VacancyId, string VacancyTitle,
    Guid? RecruiterId, string? RecruiterName, Guid StageId, string Stage, string? Outcome, DateTime StageEnteredAtUtc,
    int StageDays, bool Overdue, Guid? NextStageId, string? NextStage, byte[] RowVersion);
public record PipelineDetail(PipelineRow Application, ApplicationStage[] Stages, ScreeningSnapshot Screening,
    string? Recommendation, ApplicationActivity[] Activity);
public record PipelineOptions(ManpowerOption[] Vacancies, ManpowerOption[] Recruiters, ManpowerOption[] Stages,
    ManpowerOption[] Sources, ManpowerOption[] RejectionReasons, ManpowerOption[] WithdrawalReasons, bool CanManageCompany);
public record PipelineTransitionInput(Guid? StageId, ApplicationOutcome? Outcome, Guid? ReasonId, string? Note, byte[]? RowVersion);
public record PipelineBulkItem(Guid Id, byte[]? RowVersion);
public record PipelineBulkInput(PipelineBulkItem[]? Applications, bool Advance, ApplicationOutcome? Outcome, Guid? ReasonId, string? Note);
public record PipelineBulkResult(Guid Id, bool Succeeded, string? Problem);
public record ScreeningReviewInput(string? Recommendation, ScreeningAnswer[]? Answers, string? Note, byte[]? RowVersion);
public record PipelineAssignmentInput(Guid? RecruiterId, byte[]? RowVersion);
public record ScreeningInput(ScreeningQuestion[]? Questions, string[]? Criteria, int StageTargetDays, bool AllowReapplication, byte[]? RowVersion);
public record ScreeningResponse(ScreeningQuestion[] Questions, string[] Criteria, int StageTargetDays, bool AllowReapplication, byte[]? RowVersion);

public interface IApplicationPipelineRepository
{
    Task<PipelineApplicationRow[]> ListAsync(Guid company, Guid? assignedEmployee, PipelineFilter filter, DateTime? from, DateTime? until, CancellationToken ct);
    Task<PipelineApplicationRow?> DetailAsync(Guid company, Guid id, CancellationToken ct);
    Task<PipelineApplicationRow?> LoadDetailAsync(Guid company, Guid id, CancellationToken ct);
    Task<JobApplication?> LoadAsync(Guid company, Guid id, CancellationToken ct);
    Task<ApplicationActivity[]> ActivityAsync(Guid company, Guid application, CancellationToken ct);
    Task<VacancyScreening?> ScreeningAsync(Guid company, Guid vacancy, bool track, CancellationToken ct);
    void Add(ApplicationActivity activity);
    void Add(ApplicantCommunication communication);
    void Add(VacancyScreening screening);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}
