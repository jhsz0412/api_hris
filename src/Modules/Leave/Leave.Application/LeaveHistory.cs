using Leave.Domain;

namespace Leave.Application;

internal static class LeaveHistory
{
    internal static void Record(this ILeaveApplicationRepository repository, LeaveApplication app,
        LeaveApplicationEventKind kind, DateTime time, Guid? actor = null, string? reason = null) =>
        repository.AddEvent(new LeaveApplicationEvent
        {
            CompanyId = app.CompanyId, ApplicationId = app.Id, Sequence = app.Revision, Kind = kind,
            Status = app.Status, OccurredAtUtc = time, ActorUserId = actor, Reason = reason
        });

    internal static LeaveHistoryItem[] Describe(LeaveApplicationEvent[] history, bool canReadReasons) =>
        history.Select(item => new LeaveHistoryItem(item.Sequence, item.Kind.ToString(), item.Status.ToString(),
            item.OccurredAtUtc, canReadReasons ? item.Reason : null)).ToArray();
}
