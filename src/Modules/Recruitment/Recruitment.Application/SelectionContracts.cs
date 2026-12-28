using Recruitment.Domain;

namespace Recruitment.Application;

public record SelectionWorkspaceOptions(SelectionVacancyOption[] Vacancies, bool CanEditCompensation,
    bool CanReadInterviewEvaluations, bool CanReadAssessmentResults, bool CanReadVerificationFindings, DateOnly Today);
public record SelectionVacancyOption(Guid Id, string Number, string Title, int Headcount, int Remaining,
    Guid DepartmentId, Guid PositionId, Guid EmploymentTypeId, DateOnly TargetHiringDate,
    decimal? CompensationMin, decimal? CompensationMax, string? Currency);
public record SelectionComparison(Guid ApplicationId, string ApplicationNumber, Guid CandidateId, string CandidateName,
    string VacancyTitle, string Stage, string? ScreeningRecommendation, int InterviewCount,
    string[] InterviewRecommendations, decimal? AverageInterviewRating, int AssessmentCount,
    int CompletedAssessmentCount, int? PassedAssessmentCount, decimal? AverageAssessmentScore,
    int VerificationCount, int CompletedVerificationCount, int? ConcernVerificationCount,
    bool RequiresApproval, CandidateSelectionItem? ExistingSelection, byte[] ApplicationRowVersion);
public record CandidateSelectionInput(Guid ApplicationId, CandidateSelectionRole Role,
    CandidateSelectionRecommendation RecruiterRecommendation, CandidateSelectionRecommendation HiringManagerRecommendation,
    string? Justification, DateOnly? ProposedStartDate, decimal? ProposedCompensation, string? Currency,
    byte[]? RowVersion);
public record CandidateSelectionSubmitInput(byte[]? RowVersion);
public record CandidateSelectionFilter(Guid VacancyId, int Offset);
public record CandidateSelectionItem(Guid Id, Guid ApplicationId, string ApplicationNumber, Guid CandidateId,
    string CandidateName, Guid VacancyId, string VacancyTitle, CandidateSelectionRole Role,
    CandidateSelectionRecommendation RecruiterRecommendation, CandidateSelectionRecommendation HiringManagerRecommendation,
    string Justification, DateOnly? ProposedStartDate, decimal? ProposedCompensation, string? Currency,
    string Status, string? LastApprovalError, Guid? ApprovalRequestId, int? ApprovalWorkflowVersion,
    DateTime CreatedAtUtc, DateTime? CompletedAtUtc, byte[] RowVersion);
public record CandidateSelectionDetail(CandidateSelectionItem Selection, CandidateSelectionHistory[] History,
    Approvals.Application.ApprovalConsumerStatus? Approval);

public interface IRecruitmentSelectionRepository
{
    Task<SelectionVacancyRow[]> VacanciesAsync(Guid company, CancellationToken ct);
    Task<SelectionApplicantRow[]> ApplicantsAsync(Guid company, Guid vacancyId, Guid? assignedEmployee, CancellationToken ct);
    Task<SelectionApplicantRow?> ApplicantAsync(Guid company, Guid applicationId, bool track, CancellationToken ct);
    Task<CandidateSelection[]> ForApplicationsAsync(Guid company, Guid[] applicationIds, CancellationToken ct);
    Task<CandidateSelectionRow[]> ListAsync(Guid company, Guid vacancyId, Guid? assignedEmployee, int offset, CancellationToken ct);
    Task<CandidateSelectionRow?> LoadAsync(Guid company, Guid selectionId, bool track, CancellationToken ct);
    Task<CandidateSelection?> ForApplicationAsync(Guid company, Guid applicationId, bool track, CancellationToken ct);
    Task<CandidateSelectionHistory[]> HistoryAsync(Guid company, Guid selectionId, CancellationToken ct);
    Task<bool> HasReceiptAsync(Guid company, Guid eventId, CancellationToken ct);
    Task<CandidateSelectionApprovalQueueItem[]> DueApprovalsAsync(DateTime now, int limit, CancellationToken ct);
    void Add(CandidateSelection selection);
    void Add(CandidateSelectionHistory history);
    void Add(CandidateSelectionOutcomeReceipt receipt);
    void Add(ApplicationActivity activity);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}
