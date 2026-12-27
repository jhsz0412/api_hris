using Approvals.Application;
using Approvals.Domain;
using Microsoft.EntityFrameworkCore;

namespace Approvals.Infrastructure.Persistence;

internal sealed class ApprovalInboxRepository(ApprovalsDbContext db) : IApprovalInboxRepository
{
    public async Task<ApprovalInboxPage> ListAsync(ApprovalInboxEmployment[] employments, bool history, int offset, int limit, CancellationToken ct)
    {
        if (employments.Length == 0) return new([], false);
        var companyIds = employments.Select(item => item.CompanyId).ToArray();
        // Organization employment IDs are globally unique. The task FK also binds each employment to its company.
        var employeeIds = employments.Select(item => item.EmployeeId).ToArray();
        var rows = await (from task in db.Set<ApprovalTask>()
                          join level in db.Set<ApprovalRequestLevel>() on new { task.CompanyId, Id = task.RequestLevelId }
                              equals new { level.CompanyId, level.Id }
                          join request in db.Requests on new { level.CompanyId, Id = level.RequestId }
                              equals new { request.CompanyId, request.Id }
                          join type in db.ApplicationTypes on request.ApplicationTypeId equals type.Id
                          join workflow in db.Workflows on new { request.CompanyId, Id = request.WorkflowId }
                              equals new { workflow.CompanyId, workflow.Id }
                          where companyIds.Contains(task.CompanyId) && employeeIds.Contains(task.ApproverEmployeeId) &&
                              (history ? task.Status == ApprovalTaskStatus.Approved || task.Status == ApprovalTaskStatus.Rejected
                                  : task.Status == ApprovalTaskStatus.Pending && request.Status == ApprovalRequestStatus.Pending)
                          orderby (task.DecisionAtUtc ?? request.SubmittedAtUtc) descending, task.Id
                          select new ApprovalInboxTask(task.Id, task.CompanyId, request.Id, type.Name, workflow.Name,
                              request.WorkflowVersion, level.LevelNumber, level.NameSnapshot, task.Status,
                              request.SubmittedAtUtc, task.DecisionAtUtc)).Skip(offset).Take(limit + 1).ToArrayAsync(ct);
        return new(rows.Take(limit).ToArray(), rows.Length > limit);
    }

    public Task<ApprovalInboxMetadata> MetadataAsync(Guid companyId, Guid requestId, CancellationToken ct) =>
        (from request in db.Requests
         join type in db.ApplicationTypes on request.ApplicationTypeId equals type.Id
         join workflow in db.Workflows on new { request.CompanyId, Id = request.WorkflowId }
             equals new { workflow.CompanyId, workflow.Id }
         where request.CompanyId == companyId && request.Id == requestId
         select new ApprovalInboxMetadata(type.Name, workflow.Name)).SingleAsync(ct);

    public async Task<ApprovalTimelineEntry[]> TimelineAsync(Guid companyId, Guid requestId, CancellationToken ct)
    {
        var entries = await db.AuditEvents.Where(item => item.CompanyId == companyId && item.RequestId == requestId)
            .Select(item => new { item.Id, item.EventType, item.OccurredAtUtc, item.LevelNumber }).ToArrayAsync(ct);
        return entries.OrderBy(item => item.OccurredAtUtc).ThenBy(item => TimelineOrder(item.EventType))
            .ThenBy(item => item.LevelNumber).ThenBy(item => item.Id)
            .Select(item => new ApprovalTimelineEntry(item.Id, item.EventType.ToString(), item.OccurredAtUtc, item.LevelNumber)).ToArray();
    }

    // Transitions committed together share a timestamp. Show the action before its consequences.
    private static int TimelineOrder(ApprovalEventType type) => type switch
    {
        ApprovalEventType.RequestSubmitted => 0,
        ApprovalEventType.TaskApproved or ApprovalEventType.TaskRejected => 1,
        ApprovalEventType.LevelApproved or ApprovalEventType.LevelRejected or ApprovalEventType.LevelClosed => 2,
        ApprovalEventType.LevelActivated => 3,
        _ => 4
    };
}
