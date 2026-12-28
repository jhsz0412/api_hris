using System.ComponentModel.DataAnnotations;
using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public static class EmployeeRelationsCasePermissions
{
    public const string CasesRead = "employee-relations.cases.read";
    public const string CasesManage = "employee-relations.cases.manage";
    public const string CasesAssign = "employee-relations.cases.assign";
    public const string CasesConfidentialRead = "employee-relations.cases.confidential-read";
}

public sealed record DisciplinaryCaseInput([Required] string CaseNumber, [Required] Guid RespondentEmployeeId,
    Guid? AssignedInvestigatorEmployeeId, DisciplinaryCasePriority Priority, [Required] string Allegations,
    string? Remarks, [Required] DateOnly OpenedDate, DateOnly? TargetDecisionDate, Guid[]? IncidentIds,
    byte[]? RowVersion);

public sealed record DisciplinaryCaseAssignmentInput([Required] Guid InvestigatorEmployeeId,
    [Required] DateOnly AssignedDate, DateOnly? EndDate, string? Remarks, [Required] byte[] RowVersion);

public sealed record DisciplinaryCaseStatusInput([Required] DisciplinaryCaseStatus Status,
    Guid? ClosureReasonId, string? ClosureRemarks, [Required] byte[] RowVersion);

public sealed record CaseIncidentResponse(Guid Id, Guid IncidentReportId, DateTime LinkedAtUtc);
public sealed record CaseAssignmentResponse(Guid Id, Guid InvestigatorEmployeeId, DateOnly AssignedDate,
    DateOnly? EndDate, bool IsActive, string? Remarks);
public sealed record CaseHistoryResponse(Guid Id, string EventType, string Details, Guid? ActorUserId,
    Guid? ActorEmployeeId, DateTime OccurredAtUtc);
public sealed record DisciplinaryCaseResponse(Guid Id, string CaseNumber, Guid RespondentEmployeeId,
    Guid? AssignedInvestigatorEmployeeId, DisciplinaryCasePriority Priority, string Allegations, string? Remarks,
    DisciplinaryCaseStatus Status, DateOnly OpenedDate, DateOnly? TargetDecisionDate, DateOnly? ClosedDate,
    Guid? ClosureReasonId, string? ClosureRemarks, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc,
    byte[] RowVersion, CaseIncidentResponse[] Incidents, CaseAssignmentResponse[] Assignments,
    CaseHistoryResponse[] History);

public interface IDisciplinaryCaseRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);
    Task<DisciplinaryCase[]> ListAsync(Guid companyId, DisciplinaryCaseStatus? status, CancellationToken ct);
    Task<DisciplinaryCase?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> CaseNumberExistsAsync(Guid companyId, string normalizedNumber, Guid? exceptId, CancellationToken ct);
    void Add(DisciplinaryCase item);
    void AddIncident(CaseIncident link);
    void RemoveIncident(CaseIncident link);
    void AddAssignment(CaseAssignment assignment);
    void AddHistory(CaseHistory history);
}
