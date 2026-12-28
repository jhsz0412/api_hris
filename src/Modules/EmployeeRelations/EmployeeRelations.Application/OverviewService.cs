using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public sealed class EmployeeRelationsOverviewService(
    IEmployeeRelationsAccess access,
    IIncidentReportRepository incidents,
    IDisciplinaryCaseRepository cases,
    INoticeToExplainRepository notices,
    IInvestigationRepository investigations,
    IDisciplinaryActionRepository actions)
{
    public async Task<EmployeeRelationsOverviewResponse> OverviewAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsOverviewPermissions.OverviewRead, false);
        var incidentRows = await incidents.ListAsync(actor.CompanyId, null, ct);
        var caseRows = await cases.ListAsync(actor.CompanyId, null, ct);
        var noticeRows = await notices.ListAsync(actor.CompanyId, null, ct);
        var investigationRows = await investigations.ListAsync(actor.CompanyId, null, ct);
        var actionRows = await actions.ListAsync(actor.CompanyId, null, ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return new(
            incidentRows.Length,
            caseRows.Count(x => x.Status is not (DisciplinaryCaseStatus.Resolved or DisciplinaryCaseStatus.Closed or DisciplinaryCaseStatus.Cancelled)),
            noticeRows.Count(x => x.Status is NoticeToExplainStatus.Served or NoticeToExplainStatus.Acknowledged or NoticeToExplainStatus.ExtensionGranted),
            noticeRows.Count(x => x.ResponseDeadline < today && x.Status is NoticeToExplainStatus.Served or NoticeToExplainStatus.Acknowledged or NoticeToExplainStatus.ExtensionGranted),
            investigationRows.Count(x => !x.CompletedDate.HasValue),
            (await investigations.ListDecisionsAsync(actor.CompanyId, null, ct)).Count(x => x.Status is NoticeOfDecisionStatus.Draft or NoticeOfDecisionStatus.PendingApproval),
            actionRows.Count(x => x.Status is DisciplinaryActionStatus.Scheduled),
            caseRows.Count(x => x.Status is DisciplinaryCaseStatus.Closed));
    }

    public async Task<EmployeeRelationsHistoryEntry[]> HistoryAsync(Guid? employeeId, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsOverviewPermissions.HistoryRead, false);
        var caseRows = await cases.ListAsync(actor.CompanyId, null, ct);
        return caseRows
            .Where(x => !employeeId.HasValue || x.RespondentEmployeeId == employeeId)
            .SelectMany(x => x.History.Select(history =>
                new EmployeeRelationsHistoryEntry(history.Id, x.Id, x.CaseNumber, x.RespondentEmployeeId,
                    history.EventType, history.Details, history.OccurredAtUtc)))
            .OrderByDescending(x => x.OccurredAtUtc)
            .ToArray();
    }
}
