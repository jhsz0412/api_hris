using Approvals.Domain;

namespace Approvals.Application;

public sealed class ApprovalInboxService(IApprovalInboxAccess access, IApprovalInboxRepository inbox,
    IApprovalExecutionRepository requests, ApprovalTaskService tasks, IApprovalExecutionAccess executionAccess)
{
    public Task<ApprovalInboxPage> ListAsync(bool history, int offset, int limit, CancellationToken ct)
    {
        if (offset < 0 || limit is < 1 or > 50) throw new ArgumentException("Use a nonnegative offset and a page size from 1 to 50.");
        return inbox.ListAsync(access.ReadEmployments(), history, offset, limit, ct);
    }

    public async Task<ApprovalInboxRequest> GetAsync(Guid companyId, Guid requestId, CancellationToken ct)
    {
        var viewer = access.ReadEmployments(singleCompany: true).SingleOrDefault(item => item.CompanyId == companyId)
            ?? throw new KeyNotFoundException();
        var request = await requests.GetRequestAsync(companyId, requestId, track: false, ct)
            ?? throw new KeyNotFoundException();
        var assignedTasks = request.Levels.SelectMany(level => level.Tasks).ToArray();
        var mine = assignedTasks.Where(task => task.ApproverEmployeeId == viewer.EmployeeId).ToArray();
        if (!mine.Any(task => task.Status != ApprovalTaskStatus.Waiting)) throw new KeyNotFoundException();

        var ids = assignedTasks.Select(task => task.ApproverEmployeeId).Append(request.ApplicantEmployeeId);
        var (progress, directory) = await tasks.DescribeAsync(request, viewer.EmployeeId, ids, ct);
        var meta = await inbox.MetadataAsync(companyId, requestId, ct);
        var timeline = await inbox.TimelineAsync(companyId, requestId, ct);
        return new(meta.ApplicationTypeName, meta.WorkflowName, request.SourceRecordId, Employee(request.ApplicantEmployeeId),
            assignedTasks.Select(task => task.ApproverEmployeeId).Distinct().Select(Employee).ToArray(), progress,
            mine.Select(task => new ApprovalInboxOwnTask(task.Id, task.Status, task.Comment, task.DecisionAtUtc)).ToArray(),
            timeline, viewer.CanDecide);

        ApprovalEmployeeOption Employee(Guid id) => directory.TryGetValue(id, out var employment)
            ? new(id, employment.EmployeeNumber, employment.Name) : new(id, "", "Unavailable employment");
    }

    public Task<ApprovalDecisionResult> DecideAsync(Guid companyId, Guid requestId, Guid taskId, ApprovalInboxDecision input,
        CancellationToken ct)
    {
        if (executionAccess.RequireCompany(write: true).Actor.CompanyId != companyId)
            throw new UnauthorizedAccessException("Select the task's company for this decision.");
        return tasks.DecideAsync(requestId, taskId, input.Decision ?? throw new ArgumentException("Select a decision."), input.Comment, ct);
    }
}
