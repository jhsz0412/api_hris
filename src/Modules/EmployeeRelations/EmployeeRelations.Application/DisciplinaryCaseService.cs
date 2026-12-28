using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public sealed class DisciplinaryCaseService(IEmployeeRelationsAccess access, IDisciplinaryCaseRepository repository)
{
    public async Task<DisciplinaryCaseResponse[]> ListAsync(DisciplinaryCaseStatus? status, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsCasePermissions.CasesRead, false);
        return (await repository.ListAsync(actor.CompanyId, status, ct)).Select(Describe).ToArray();
    }

    public async Task<DisciplinaryCaseResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsCasePermissions.CasesConfidentialRead, false);
        var item = await repository.GetAsync(actor.CompanyId, id, false, ct)
            ?? throw new KeyNotFoundException("Disciplinary case not found.");
        return Describe(item);
    }

    public async Task<DisciplinaryCaseResponse> SaveAsync(Guid? id, DisciplinaryCaseInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsCasePermissions.CasesManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "DisciplinaryCases", async () =>
        {
            DisciplinaryCase? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Disciplinary case not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
                if (existing.Status is DisciplinaryCaseStatus.Resolved or DisciplinaryCaseStatus.Closed or DisciplinaryCaseStatus.Cancelled)
                    throw new InvalidOperationException("Finalized disciplinary cases are immutable.");
            }
            var item = existing ?? new DisciplinaryCase { CompanyId = actor.CompanyId };
            item.CaseNumber = input.CaseNumber;
            item.RespondentEmployeeId = input.RespondentEmployeeId;
            item.AssignedInvestigatorEmployeeId = input.AssignedInvestigatorEmployeeId;
            item.Priority = input.Priority;
            item.Allegations = input.Allegations;
            item.Remarks = input.Remarks;
            item.OpenedDate = input.OpenedDate;
            item.TargetDecisionDate = input.TargetDecisionDate;
            item.Validate();
            if (await repository.CaseNumberExistsAsync(actor.CompanyId, item.NormalizedCaseNumber, id, ct))
                throw new InvalidOperationException("A disciplinary case with this case number already exists.");
            if (existing is null)
            {
                repository.Add(item);
                repository.AddHistory(new CaseHistory
                {
                    CompanyId = actor.CompanyId,
                    CaseId = item.Id,
                    EventType = "Opened",
                    Details = "Disciplinary case opened.",
                    ActorUserId = actor.UserId,
                    OccurredAtUtc = DateTime.UtcNow
                });
            }
            else
            {
                repository.AddHistory(new CaseHistory
                {
                    CompanyId = actor.CompanyId,
                    CaseId = item.Id,
                    EventType = "Updated",
                    Details = "Disciplinary case details updated.",
                    ActorUserId = actor.UserId,
                    OccurredAtUtc = DateTime.UtcNow
                });
            }
            var desired = (input.IncidentIds ?? []).Distinct().ToHashSet();
            if (existing is not null)
                foreach (var removed in existing.Incidents.Where(x => !desired.Contains(x.IncidentReportId)).ToArray())
                {
                    repository.RemoveIncident(removed);
                    existing.Incidents.Remove(removed);
                }
            foreach (var incidentId in desired)
            {
                if (existing?.Incidents.Any(x => x.IncidentReportId == incidentId) == true) continue;
                repository.AddIncident(new CaseIncident
                {
                    CompanyId = actor.CompanyId,
                    CaseId = item.Id,
                    IncidentReportId = incidentId,
                    LinkedAtUtc = DateTime.UtcNow
                });
            }
            return item;
        }, ct);
        return Describe(saved);
    }

    public async Task<DisciplinaryCaseResponse> AssignAsync(Guid id, DisciplinaryCaseAssignmentInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsCasePermissions.CasesAssign, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "DisciplinaryCases", async () =>
        {
            var item = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Disciplinary case not found.");
            CheckVersion(item.RowVersion, input.RowVersion);
            foreach (var active in item.Assignments.Where(x => x.IsActive)) active.IsActive = false;
            item.AssignedInvestigatorEmployeeId = input.InvestigatorEmployeeId;
            repository.AddAssignment(new CaseAssignment
            {
                CompanyId = actor.CompanyId,
                CaseId = item.Id,
                InvestigatorEmployeeId = input.InvestigatorEmployeeId,
                AssignedDate = input.AssignedDate,
                EndDate = input.EndDate,
                IsActive = true,
                Remarks = input.Remarks
            });
            item.Status = DisciplinaryCaseStatus.UnderInvestigation;
            repository.AddHistory(new CaseHistory
            {
                CompanyId = actor.CompanyId,
                CaseId = item.Id,
                EventType = "Assigned",
                Details = "Case investigator assigned.",
                ActorUserId = actor.UserId,
                OccurredAtUtc = DateTime.UtcNow
            });
            return item;
        }, ct);
        return Describe(saved);
    }

    public async Task<DisciplinaryCaseResponse> ChangeStatusAsync(Guid id, DisciplinaryCaseStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsCasePermissions.CasesManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "DisciplinaryCases", async () =>
        {
            var item = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Disciplinary case not found.");
            CheckVersion(item.RowVersion, input.RowVersion);
            if (item.Status is DisciplinaryCaseStatus.Closed or DisciplinaryCaseStatus.Cancelled)
                throw new InvalidOperationException("Closed or cancelled cases cannot change status.");
            item.Status = input.Status;
            if (input.Status is DisciplinaryCaseStatus.Resolved or DisciplinaryCaseStatus.Closed)
            {
                item.ClosedDate = DateOnly.FromDateTime(DateTime.UtcNow);
                item.ClosureReasonId = input.ClosureReasonId;
                item.ClosureRemarks = input.ClosureRemarks;
                if (input.Status == DisciplinaryCaseStatus.Closed)
                    item.Status = DisciplinaryCaseStatus.Closed;
            }
            repository.AddHistory(new CaseHistory
            {
                CompanyId = actor.CompanyId,
                CaseId = item.Id,
                EventType = "StatusChanged",
                Details = $"Status changed to {item.Status}.",
                ActorUserId = actor.UserId,
                OccurredAtUtc = DateTime.UtcNow
            });
            return item;
        }, ct);
        return Describe(saved);
    }

    private static DisciplinaryCaseResponse Describe(DisciplinaryCase item) =>
        new(item.Id, item.CaseNumber, item.RespondentEmployeeId, item.AssignedInvestigatorEmployeeId,
            item.Priority, item.Allegations, item.Remarks, item.Status, item.OpenedDate, item.TargetDecisionDate,
            item.ClosedDate, item.ClosureReasonId, item.ClosureRemarks, item.CreatedAtUtc, item.UpdatedAtUtc,
            item.RowVersion,
            item.Incidents.Select(x => new CaseIncidentResponse(x.Id, x.IncidentReportId, x.LinkedAtUtc)).ToArray(),
            item.Assignments.OrderByDescending(x => x.AssignedDate).Select(x =>
                new CaseAssignmentResponse(x.Id, x.InvestigatorEmployeeId, x.AssignedDate, x.EndDate, x.IsActive, x.Remarks)).ToArray(),
            item.History.OrderByDescending(x => x.OccurredAtUtc).Select(x =>
                new CaseHistoryResponse(x.Id, x.EventType, x.Details, x.ActorUserId, x.ActorEmployeeId, x.OccurredAtUtc)).ToArray());

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(supplied)) throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}
