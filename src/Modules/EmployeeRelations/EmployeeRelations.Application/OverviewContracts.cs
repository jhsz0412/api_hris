using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public static class EmployeeRelationsOverviewPermissions
{
    public const string OverviewRead = "employee-relations.overview.read";
    public const string HistoryRead = "employee-relations.history.read";
}

public sealed record EmployeeRelationsOverviewResponse(int ReportedIncidents, int OpenCases,
    int PendingNteResponses, int OverdueNteResponses, int OngoingInvestigations,
    int PendingDecisions, int ScheduledActions, int ClosedCases);

public sealed record EmployeeRelationsHistoryEntry(Guid Id, Guid CaseId, string CaseNumber,
    Guid RespondentEmployeeId, string EventType, string Details, DateTime OccurredAtUtc);
