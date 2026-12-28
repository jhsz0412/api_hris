using System.ComponentModel.DataAnnotations;
using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public static class EmployeeRelationsNoticePermissions
{
    public const string NoticesRead = "employee-relations.notices.read";
    public const string NoticesManage = "employee-relations.notices.manage";
    public const string NoticesIssue = "employee-relations.notices.issue";
    public const string MyNoticesRead = "employee-relations.notices.my";
}

public sealed record NoticeToExplainInput([Required] string NoticeNumber, [Required] Guid CaseId,
    [Required] Guid RespondentEmployeeId, [Required] string Allegations, [Required] string Instructions,
    [Required] DateOnly IssuanceDate, int ResponseDays, byte[]? RowVersion);

public sealed record NoticeServiceInput([Required] DateOnly ServiceDate, [Required] string ServiceMethod,
    string? ServedToName, [Required] byte[] RowVersion);

public sealed record EmployeeExplanationInput([Required] string ExplanationText, [Required] byte[] RowVersion);
public sealed record NoticeStatusInput([Required] NoticeToExplainStatus Status, [Required] byte[] RowVersion);
public sealed record NoticeSubmissionInput([Required] byte[] RowVersion);

public sealed record NoticeServiceResponse(Guid Id, DateOnly ServiceDate, string ServiceMethod,
    string? ServedToName, DateTime RecordedAtUtc);
public sealed record EmployeeExplanationResponse(Guid Id, Guid RespondentEmployeeId, string ExplanationText,
    DateTime SubmittedAtUtc, byte[] RowVersion);
public sealed record NoticeToExplainResponse(Guid Id, string NoticeNumber, Guid CaseId, Guid RespondentEmployeeId,
    string Allegations, string Instructions, DateOnly IssuanceDate, DateOnly? ServiceDate,
    DateOnly ResponseDeadline, NoticeToExplainStatus Status, Guid? ApprovalRequestId, DateTime? IssuedAtUtc,
    DateTime? CancelledAtUtc, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion,
    NoticeServiceResponse[] ServiceRecords, EmployeeExplanationResponse[] Explanations,
    Guid? SubmissionKey, string? SubmissionFailure);

public interface INoticeToExplainRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);
    Task<NoticeToExplain[]> ListAsync(Guid companyId, Guid? employeeId, CancellationToken ct);
    Task<NoticeToExplain?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> NoticeNumberExistsAsync(Guid companyId, string normalizedNumber, Guid? exceptId, CancellationToken ct);
    void Add(NoticeToExplain notice);
    void AddService(NoticeServiceRecord record);
    void AddExplanation(EmployeeExplanation explanation);
}
