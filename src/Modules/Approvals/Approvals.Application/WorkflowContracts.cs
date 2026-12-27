using System.ComponentModel.DataAnnotations;
using Approvals.Domain;

namespace Approvals.Application;

public static class ApprovalPermissions
{
    public const string Read = "approvals.workflows.read";
    public const string Manage = "approvals.workflows.manage";
    public const string Decide = "approvals.tasks.decide";
    public const string Cancel = "approvals.requests.cancel";
    public const string InboxRead = "approvals.inbox.read";
}

public sealed record ApprovalActor(Guid CompanyId, Guid UserId, Guid? EmployeeId, Guid CorrelationId);

public interface IApprovalAccess
{
    ApprovalActor RequireCompany(bool management);
}

public interface IApprovalWorkflowRepository
{
    Task<T> WriteAsync<T>(Guid companyId, Func<Task<T>> change, CancellationToken ct);
    Task<ApprovalApplicationType[]> ApplicationTypesAsync(CancellationToken ct);
    Task<ApprovalApplicationType?> ApplicationTypeAsync(string code, CancellationToken ct);
    Task<ApprovalWorkflowSummary[]> ListAsync(Guid companyId, CancellationToken ct);
    Task<ApprovalWorkflow?> CurrentAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> CodeExistsAsync(Guid companyId, Guid applicationTypeId, string code, CancellationToken ct);
    Task<ApprovalWorkflow[]> ActiveAsync(Guid companyId, Guid applicationTypeId, DateOnly? date, CancellationToken ct);
    void Add(ApprovalWorkflow workflow);
    void Add(ApprovalAuditEvent auditEvent);
}

public sealed record ApprovalLevelInput(int LevelNumber, [Required] string Name, ApprovalCompletionRule CompletionRule,
    [Required] Guid[] ApproverEmployeeIds, bool AllowSelfApproval = false);

public sealed record ApprovalWorkflowInput([Required] string ApplicationTypeCode, [Required] string Code,
    [Required] string Name, ApprovalMode ApprovalMode, int MaximumLevels, ApprovalCoverageMode CoverageMode,
    [Required] DateOnly? EffectiveFrom, DateOnly? EffectiveTo, [Required] ApprovalLevelInput[] Levels,
    [Required] Guid[] CoverageIds, byte[]? RowVersion);

public sealed record ApprovalWorkflowStatusInput([Required] bool? IsActive, [Required] byte[] RowVersion);
public sealed record ApprovalApplicationTypeOption(string Code, string Name, bool IsEnabled, bool IsConsumerAvailable);
public sealed record ApprovalEmployeeOption(Guid Id, string Code, string Name);
public sealed record ApprovalDepartmentOption(Guid Id, string Code, string Name);
public sealed record ApprovalWorkflowOptions(ApprovalApplicationTypeOption[] ApplicationTypes, ApprovalEmployeeOption[] Employees,
    ApprovalDepartmentOption[] Departments, DateOnly BusinessDate);

public sealed record ApprovalWorkflowSummary(Guid Id, string ApplicationTypeCode, string Code, string Name, int Version,
    ApprovalMode ApprovalMode, ApprovalCoverageMode CoverageMode, bool IsActive, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

public sealed record ApprovalWorkflowDetails(ApprovalWorkflowSummary Workflow, int MaximumLevels, Guid[] CoverageIds,
    ApprovalLevelInput[] Levels, byte[] RowVersion);

public sealed record ApprovalResolvedLevel(int LevelNumber, string Name, ApprovalCompletionRule CompletionRule,
    bool AllowSelfApproval, ApprovalEmployeeOption[] Approvers);
public sealed record ApprovalRoutePreview(ApprovalWorkflowSummary Workflow, Guid WorkflowRevisionId, DateOnly BusinessDate,
    ApprovalEmployeeOption Applicant, ApprovalResolvedLevel[] Levels);
