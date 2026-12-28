using Recruitment.Domain;

namespace Recruitment.Application;

public sealed record JobOfferInput(Guid ApplicationId, DateOnly ProposedStartDate, decimal Compensation, string? Currency,
    string? BenefitsSummary, string? Terms, DateOnly ValidThrough, byte[]? RowVersion);
public sealed record JobOfferFilter(Guid? VacancyId, int Offset);
public sealed record JobOfferActionInput(byte[]? RowVersion);
public sealed record JobOfferHireInput(Guid EmployeeId, bool IdentityVerified, string? IdentityVerificationReason, byte[]? RowVersion);
public sealed record JobOfferResponseInput(string? AccessCode, bool Accept, Guid? DeclineReasonId);
public sealed record JobOfferAccessInput(string? AccessCode);
public sealed record JobOfferItem(Guid Id, Guid ApplicationId, Guid CandidateId, Guid VacancyId, string Number,
    int Version, string CandidateName, string VacancyTitle, Guid DepartmentId, Guid PositionId, Guid EmploymentTypeId,
    Guid? WorkLocationId, DateOnly ProposedStartDate, decimal? Compensation, string? Currency, string BenefitsSummary,
    string Terms, DateOnly ValidThrough, string Status, DateTime? IssuedAtUtc, DateTime? RespondedAtUtc,
    Guid? ApprovalRequestId, Guid? DeclineReasonId, string? LastApprovalError, byte[] RowVersion);
public sealed record JobOfferDetail(JobOfferItem Offer, JobOfferHistory[] History, Approvals.Application.ApprovalConsumerStatus? Approval);
public sealed record JobOfferHiringOptions(Guid ApplicationId, string ApplicationStage, Guid? EmployeeId,
    bool IsInternalCandidate, bool IsComplete, CandidateEmploymentOption[] Employees);
public sealed record JobOfferHiringResult(Guid ApplicationId, Guid CandidateId, Guid EmployeeId, string ApplicationStage,
    string VacancyStatus);
public sealed record JobOfferCandidateFileItem(Guid Id, string Name, string Purpose, string ContentType, long Size,
    DateTime UploadedAtUtc);
public sealed record JobOfferCandidateFileContent(Stream Content, string FileName, string ContentType);
public interface IHiredCandidateEmployeeFileAccess
{
    Task EnsureEmployeeFileAccessAsync(Guid employeeId, CancellationToken ct);
}
public sealed record JobOfferResponseReceipt(string Reference, string Status, DateTime RespondedAtUtc);
public sealed record JobOfferAccessRow(JobOffer Offer, CareerAccessGrant Grant);
public sealed record JobOfferCandidateOption(Guid ApplicationId, Guid CandidateId, string CandidateName,
    Guid VacancyId, string VacancyTitle, DateOnly TargetHiringDate);
public sealed record JobOfferWorkspaceOptions(JobOfferCandidateOption[] Candidates, ManpowerOption[] DeclineReasons,
    bool CanEditCompensation, DateOnly Today);
public sealed record JobOfferCandidateView(string Reference, string CandidateName, string VacancyTitle, string Number,
    DateOnly ProposedStartDate, decimal Compensation, string Currency, string BenefitsSummary, string Terms,
    DateOnly ValidThrough, string Status, ManpowerOption[] DeclineReasons);
public sealed record InternalJobOfferItem(Guid Id, JobOfferCandidateView Offer);
public sealed record JobOfferEligibleApplicant(CandidateSelection Selection, SelectionApplicantRow Applicant);

public interface IJobOfferRepository
{
    Task<JobOfferRow[]> ListAsync(Guid company, Guid? vacancyId, int offset, CancellationToken ct);
    Task<JobOfferRow?> LoadAsync(Guid company, Guid offerId, bool track, CancellationToken ct);
    Task<JobOfferRow?> LatestForApplicationAsync(Guid company, Guid applicationId, bool track, CancellationToken ct);
    Task<JobOfferHistory[]> HistoryAsync(Guid company, Guid offerId, CancellationToken ct);
    Task<bool> HasReceiptAsync(Guid company, Guid eventId, CancellationToken ct);
    Task<JobOfferAccessRow?> AccessAsync(Guid company, string tokenHash, DateTime now, bool track, CancellationToken ct);
    Task<CareerAccessGrant?> AccessGrantForApplicationAsync(Guid company, Guid applicationId, bool track, CancellationToken ct);
    Task<JobOffer[]> DueApprovalsAsync(DateTime now, int limit, CancellationToken ct);
    Task<JobOffer[]> DueExpiryAsync(DateOnly throughDate, int limit, CancellationToken ct);
    Task<JobOfferRow[]> EmployeeOffersAsync(Guid company, Guid employee, CancellationToken ct);
    Task<JobOfferEligibleApplicant[]> EligibleApplicantsAsync(Guid company, Guid? assignedEmployee, CancellationToken ct);
    Task<CandidateFile[]> HiredCandidateFilesAsync(Guid company, Guid employeeId, Guid? fileId, CancellationToken ct);
    Task<RecruitmentReference?> DeclineReasonAsync(Guid company, Guid reasonId, CancellationToken ct);
    void Add(JobOffer offer);
    void Add(JobOfferHistory history);
    void Add(JobOfferOutcomeReceipt receipt);
    void Add(ApplicationActivity activity);
    void Add(CandidateEvent entry);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}
