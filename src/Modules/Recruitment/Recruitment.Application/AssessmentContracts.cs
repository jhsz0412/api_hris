using Recruitment.Domain;

namespace Recruitment.Application;

public record CandidateAssessmentFilter(int Offset, CandidateAssessmentStatus? Status);
public record CandidateAssessmentInput(Guid ApplicationId, Guid TypeId, Guid? AssignedToEmployeeId, string? Instructions,
    DateOnly? ScheduledOn, DateOnly? DueOn, decimal? MaximumScore, decimal? PassingScore, byte[]? RowVersion);
public record CandidateAssessmentResultInput(Guid EvaluatorEmployeeId, decimal? Score, string? Remarks, byte[]? RowVersion);
public record CandidateAssessmentCancelInput(byte[]? RowVersion);
public record CandidateVerificationFilter(int Offset, CandidateVerificationStatus? Status);
public record CandidateVerificationCreateInput(Guid ApplicationId, Guid TypeId, Guid ResponsibleVerifierId,
    bool ConsentObtained, string? ConsentEvidence);
public record CandidateVerificationUpdateInput(Guid ResponsibleVerifierId, CandidateVerificationStatus Status,
    bool ConsentObtained, string? ConsentEvidence, string? Findings, byte[]? RowVersion);
public record AssessmentOption(Guid Id, string Name);
public record AssessmentApplicationOption(Guid Id, string Number, string CandidateName, string VacancyTitle);
public record AssessmentOptions(AssessmentOption[] Types, AssessmentOption[] Employees,
    AssessmentApplicationOption[] Applications);
public record AssessmentAttachmentItem(Guid Id, string Name, string ContentType, long Size, DateTime UploadedAtUtc);
public record CandidateAssessmentItem(Guid Id, Guid ApplicationId, string ApplicationNumber, Guid CandidateId,
    string CandidateName, string VacancyTitle, Guid TypeId, string TypeName, Guid? AssignedToEmployeeId,
    string? AssignedToName, string? Instructions, DateOnly? ScheduledOn, DateOnly? DueOn,
    decimal? MaximumScore, decimal? PassingScore, decimal? Score, string Status, Guid? EvaluatorEmployeeId,
    string? EvaluatorName, string? Remarks, DateTime CreatedAtUtc, DateTime? CompletedAtUtc,
    AssessmentAttachmentItem[] Attachments, byte[] RowVersion);
public record CandidateVerificationItem(Guid Id, Guid ApplicationId, string ApplicationNumber, Guid CandidateId,
    string CandidateName, string VacancyTitle, Guid TypeId, string TypeName, Guid ResponsibleVerifierId,
    string ResponsibleVerifierName, string Status, bool ConsentObtained, DateTime? ConsentObtainedAtUtc,
    string? ConsentEvidence, DateTime? StartedAtUtc, DateTime? CompletedAtUtc, string? Findings,
    AssessmentAttachmentItem[] Attachments, byte[] RowVersion);
public record AssessmentFileContent(Stream Stream, string FileName, string ContentType);

public interface IRecruitmentAssessmentRepository
{
    Task<CandidateAssessmentRow[]> AssessmentsAsync(Guid company, CandidateAssessmentFilter filter, CancellationToken ct);
    Task<CandidateAssessment[]> AssessmentsForApplicationsAsync(Guid company, Guid[] applicationIds, CancellationToken ct);
    Task<CandidateAssessmentRow?> AssessmentDetailAsync(Guid company, Guid id, CancellationToken ct);
    Task<CandidateAssessment?> AssessmentAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<CandidateAssessmentAttachment[]> AssessmentAttachmentsAsync(Guid company, Guid[] ids, CancellationToken ct);
    Task<CandidateAssessmentAttachment?> AssessmentAttachmentAsync(Guid company, Guid id, Guid attachmentId, CancellationToken ct);
    Task<CandidateVerificationRow[]> VerificationsAsync(Guid company, CandidateVerificationFilter filter, CancellationToken ct);
    Task<CandidateVerification[]> VerificationsForApplicationsAsync(Guid company, Guid[] applicationIds, CancellationToken ct);
    Task<CandidateVerificationRow?> VerificationDetailAsync(Guid company, Guid id, CancellationToken ct);
    Task<CandidateVerification?> VerificationAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<CandidateVerificationAttachment[]> VerificationAttachmentsAsync(Guid company, Guid[] ids, CancellationToken ct);
    Task<CandidateVerificationAttachment?> VerificationAttachmentAsync(Guid company, Guid id, Guid attachmentId, CancellationToken ct);
    Task RecordAttachmentAccessAsync(Guid company, Guid actor, string entity, Guid id, CancellationToken ct);
    void Add(CandidateAssessment assessment);
    void Add(CandidateAssessmentAttachment attachment);
    void Add(CandidateVerification verification);
    void Add(CandidateVerificationAttachment attachment);
    Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct);
}
