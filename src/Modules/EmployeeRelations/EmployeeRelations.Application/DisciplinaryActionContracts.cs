using System.ComponentModel.DataAnnotations;
using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public static class EmployeeRelationsActionPermissions
{
    public const string ActionsRead = "employee-relations.actions.read";
    public const string ActionsManage = "employee-relations.actions.manage";
    public const string ActionsExecute = "employee-relations.actions.execute";
}

public sealed record DisciplinaryActionInput([Required] string ActionNumber, [Required] Guid CaseId,
    [Required] Guid DecisionId, [Required] Guid EmployeeId, [Required] Guid ActionTypeId,
    [Required] string Reason, [Required] DateOnly EffectiveDate, DateOnly? EndDate, byte[]? RowVersion);

public sealed record DisciplinaryActionStatusInput([Required] DisciplinaryActionStatus Status,
    string? ExecutionNotes, [Required] byte[] RowVersion);

public sealed record DisciplinaryActionHistoryResponse(Guid Id, string EventType, string Details, DateTime OccurredAtUtc);
public sealed record DisciplinaryActionResponse(Guid Id, string ActionNumber, Guid CaseId, Guid DecisionId,
    Guid EmployeeId, Guid ActionTypeId, string Reason, DateOnly EffectiveDate, DateOnly? EndDate,
    DisciplinaryActionStatus Status, string? ExecutionNotes, DateTime? ExecutedAtUtc,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion,
    DisciplinaryActionHistoryResponse[] History);

public interface IDisciplinaryActionRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);
    Task<DisciplinaryAction[]> ListAsync(Guid companyId, Guid? employeeId, CancellationToken ct);
    Task<DisciplinaryAction?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> ActionNumberExistsAsync(Guid companyId, string actionNumber, Guid? exceptId, CancellationToken ct);
    void Add(DisciplinaryAction item);
    void AddHistory(DisciplinaryActionHistory history);
    Task<string?> ActionTypeCodeAsync(Guid companyId, Guid actionTypeId, CancellationToken ct);
}

public interface IDisciplinaryActionPersonnelExecutor
{
    Task<DisciplinaryPersonnelExecutionResult> ExecuteAsync(Guid companyId, DisciplinaryAction action,
        string actionTypeCode, CancellationToken ct);
}

public sealed record DisciplinaryPersonnelExecutionResult(bool Executed, bool RequiresManualProcessing,
    string? PersonnelActionReference, string? Message);
