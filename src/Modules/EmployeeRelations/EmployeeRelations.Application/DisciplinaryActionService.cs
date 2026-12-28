using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public sealed class DisciplinaryActionService(IEmployeeRelationsAccess access, IDisciplinaryActionRepository repository)
{
    public async Task<DisciplinaryActionResponse[]> ListAsync(Guid? employeeId, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsActionPermissions.ActionsRead, false);
        return (await repository.ListAsync(actor.CompanyId, employeeId, ct)).Select(Describe).ToArray();
    }

    public async Task<DisciplinaryActionResponse> SaveAsync(Guid? id, DisciplinaryActionInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsActionPermissions.ActionsManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "DisciplinaryActions", async () =>
        {
            DisciplinaryAction? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetAsync(actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Disciplinary action not found.");
                CheckVersion(existing.RowVersion, input.RowVersion);
                if (existing.Status is not DisciplinaryActionStatus.Draft)
                    throw new InvalidOperationException("Only draft disciplinary actions can be edited.");
            }
            var item = existing ?? new DisciplinaryAction { CompanyId = actor.CompanyId };
            item.ActionNumber = input.ActionNumber;
            item.CaseId = input.CaseId;
            item.DecisionId = input.DecisionId;
            item.EmployeeId = input.EmployeeId;
            item.ActionTypeId = input.ActionTypeId;
            item.Reason = input.Reason;
            item.EffectiveDate = input.EffectiveDate;
            item.EndDate = input.EndDate;
            item.Validate();
            if (await repository.ActionNumberExistsAsync(actor.CompanyId, item.ActionNumber, id, ct))
                throw new InvalidOperationException("A disciplinary action with this number already exists.");
            if (existing is null)
            {
                repository.Add(item);
                repository.AddHistory(new DisciplinaryActionHistory
                {
                    CompanyId = actor.CompanyId,
                    ActionId = item.Id,
                    EventType = "DraftCreated",
                    Details = "Disciplinary action draft created."
                });
            }
            return item;
        }, ct);
        return Describe(saved);
    }

    public async Task<DisciplinaryActionResponse> ExecuteAsync(Guid id, DisciplinaryActionStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsActionPermissions.ActionsExecute, true);
        var saved = await repository.WriteAsync(actor.CompanyId, "DisciplinaryActions.Execute", async () =>
        {
            var item = await repository.GetAsync(actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Disciplinary action not found.");
            CheckVersion(item.RowVersion, input.RowVersion);
            if (item.Status is DisciplinaryActionStatus.Executed or DisciplinaryActionStatus.Cancelled)
                throw new InvalidOperationException("Executed or cancelled actions cannot be executed again.");
            if (input.Status == DisciplinaryActionStatus.Scheduled)
            {
                item.Status = DisciplinaryActionStatus.Scheduled;
                item.ExecutionNotes = "Scheduled for effective date.";
            }
            else if (input.Status == DisciplinaryActionStatus.Executed)
            {
                item.Status = DisciplinaryActionStatus.Executed;
                item.ExecutionNotes = input.ExecutionNotes;
                item.ExecutedAtUtc = DateTime.UtcNow;
            }
            else if (input.Status == DisciplinaryActionStatus.Failed)
            {
                item.Status = DisciplinaryActionStatus.Failed;
                item.ExecutionNotes = input.ExecutionNotes;
            }
            else if (input.Status == DisciplinaryActionStatus.Cancelled)
                item.Status = DisciplinaryActionStatus.Cancelled;
            else
                throw new ArgumentException("Unsupported disciplinary action execution status.");
            repository.AddHistory(new DisciplinaryActionHistory
            {
                CompanyId = actor.CompanyId,
                ActionId = item.Id,
                EventType = input.Status.ToString(),
                Details = input.ExecutionNotes ?? $"Action transitioned to {input.Status}.",
                OccurredAtUtc = DateTime.UtcNow
            });
            return item;
        }, ct);
        return Describe(saved);
    }

    private static DisciplinaryActionResponse Describe(DisciplinaryAction item) =>
        new(item.Id, item.ActionNumber, item.CaseId, item.DecisionId, item.EmployeeId, item.ActionTypeId,
            item.Reason, item.EffectiveDate, item.EndDate, item.Status, item.ExecutionNotes, item.ExecutedAtUtc,
            item.CreatedAtUtc, item.UpdatedAtUtc, item.RowVersion,
            item.History.OrderByDescending(x => x.OccurredAtUtc).Select(x =>
                new DisciplinaryActionHistoryResponse(x.Id, x.EventType, x.Details, x.OccurredAtUtc)).ToArray());

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(supplied)) throw new InvalidOperationException("Record changed. Reload and try again.");
    }
}
