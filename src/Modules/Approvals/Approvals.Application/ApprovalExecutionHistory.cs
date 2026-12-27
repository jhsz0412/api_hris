using Approvals.Domain;

namespace Approvals.Application;

internal sealed class ApprovalExecutionHistory(IApprovalExecutionRepository repository, ApprovalRequest request,
    Guid correlationId, Guid? actorUserId, Guid? actorEmployeeId, DateTime nowUtc)
{
    internal void Record(ApprovalEventType type, Guid? taskId = null, int? levelNumber = null) =>
        repository.Add(new ApprovalAuditEvent(request.CompanyId, type, correlationId, nowUtc, request.WorkflowId,
            request.Id, taskId, actorUserId, actorEmployeeId, levelNumber));

    internal void RecordLevelChanges(IReadOnlyDictionary<Guid, ApprovalLevelStatus>? previous)
    {
        foreach (var level in request.Levels)
        {
            if (previous?.GetValueOrDefault(level.Id) == level.Status) continue;
            var action = level.Status switch
            {
                ApprovalLevelStatus.Active => ApprovalEventType.LevelActivated,
                ApprovalLevelStatus.Approved => ApprovalEventType.LevelApproved,
                ApprovalLevelStatus.Rejected => ApprovalEventType.LevelRejected,
                ApprovalLevelStatus.Closed => ApprovalEventType.LevelClosed,
                _ => (ApprovalEventType?)null
            };
            if (action.HasValue) Record(action.Value, levelNumber: level.LevelNumber);
        }
    }

    internal void RecordOutcome()
    {
        if (request.Status == ApprovalRequestStatus.Pending) return;
        var message = ApprovalOutboxMessage.FromOutcome(request);
        Record(message.EventType);
        repository.Add(message);
    }

    internal static ApprovalRequestReceipt Receipt(ApprovalRequest request) =>
        new(request.Id, request.WorkflowId, request.WorkflowVersion, request.Status);

    internal static void Cancel(IApprovalExecutionRepository repository, ApprovalRequest request, Guid correlationId,
        Guid? actorUserId, Guid? actorEmployeeId, DateTime nowUtc)
    {
        if (request.Status == ApprovalRequestStatus.Cancelled) return;
        var previous = request.Levels.ToDictionary(level => level.Id, level => level.Status);
        request.Cancel(nowUtc);
        var history = new ApprovalExecutionHistory(repository, request, correlationId, actorUserId, actorEmployeeId, nowUtc);
        history.RecordLevelChanges(previous);
        history.RecordOutcome();
    }
}
