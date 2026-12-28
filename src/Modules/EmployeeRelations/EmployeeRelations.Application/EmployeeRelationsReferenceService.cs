using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public sealed class EmployeeRelationsReferenceService(IEmployeeRelationsAccess access, IEmployeeRelationsReferenceRepository repository)
{
    public Task<EmployeeRelationsReferenceResponse[]> ListAsync(EmployeeRelationsReferenceKind kind, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPermissions.ReferencesRead, false);
        return ListInternalAsync(kind, actor.CompanyId, ct);
    }

    private async Task<EmployeeRelationsReferenceResponse[]> ListInternalAsync(EmployeeRelationsReferenceKind kind, Guid companyId, CancellationToken ct) =>
        (await repository.ListAsync(kind, companyId, ct)).Select(Describe).ToArray();

    public async Task<EmployeeRelationsReferenceResponse> GetAsync(EmployeeRelationsReferenceKind kind, Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPermissions.ReferencesRead, false);
        var item = await repository.GetAsync(kind, actor.CompanyId, id, false, ct)
            ?? throw new KeyNotFoundException("Employee Relations reference record not found.");
        return Describe(item);
    }

    public async Task<EmployeeRelationsReferenceResponse> SaveAsync(EmployeeRelationsReferenceKind kind, Guid? id,
        EmployeeRelationsReferenceInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPermissions.ReferencesManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, $"References.{kind}", async () =>
        {
            EmployeeRelationsReferenceRecord? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetAsync(kind, actor.CompanyId, key, true, ct)
                    ?? throw new KeyNotFoundException("Employee Relations reference record not found.");
                if (existing.RowVersion is not { Length: > 0 } || input.RowVersion is null || !existing.RowVersion.SequenceEqual(input.RowVersion))
                    throw new InvalidOperationException("Record changed. Reload and try again.");
            }
            var item = existing ?? Create(kind, actor.CompanyId);
            Apply(item, input);
            if (await repository.CodeExistsAsync(kind, actor.CompanyId, item.NormalizedCode, id, ct))
                throw new InvalidOperationException("A reference record with this code already exists.");
            if (existing is null) repository.Add(kind, item);
            return item;
        }, ct);
        return Describe(saved);
    }

    public async Task<EmployeeRelationsReferenceResponse> SetStatusAsync(EmployeeRelationsReferenceKind kind, Guid id,
        EmployeeRelationsReferenceStatusInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(EmployeeRelationsPermissions.ReferencesManage, true);
        var saved = await repository.WriteAsync(actor.CompanyId, $"References.{kind}", async () =>
        {
            var item = await repository.GetAsync(kind, actor.CompanyId, id, true, ct)
                ?? throw new KeyNotFoundException("Employee Relations reference record not found.");
            if (input.IsActive is not bool active) throw new ArgumentException("An active status is required.");
            if (item.RowVersion is not { Length: > 0 } || input.RowVersion is null || !item.RowVersion.SequenceEqual(input.RowVersion))
                throw new InvalidOperationException("Record changed. Reload and try again.");
            item.IsActive = active;
            return item;
        }, ct);
        return Describe(saved);
    }

    private static EmployeeRelationsReferenceRecord Create(EmployeeRelationsReferenceKind kind, Guid companyId) =>
        kind switch
        {
            EmployeeRelationsReferenceKind.IncidentTypes => new IncidentType { CompanyId = companyId },
            EmployeeRelationsReferenceKind.ViolationClassifications => new ViolationClassification { CompanyId = companyId },
            EmployeeRelationsReferenceKind.SeverityLevels => new SeverityLevel { CompanyId = companyId },
            EmployeeRelationsReferenceKind.DisciplinaryActionTypes => new DisciplinaryActionType { CompanyId = companyId },
            EmployeeRelationsReferenceKind.CaseClosureReasons => new CaseClosureReason { CompanyId = companyId },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    private static void Apply(EmployeeRelationsReferenceRecord item, EmployeeRelationsReferenceInput input)
    {
        item.Code = input.Code;
        item.Name = input.Name;
        item.Description = input.Description;
        item.IsActive = input.IsActive;
        item.Validate();
    }

    private static EmployeeRelationsReferenceResponse Describe(EmployeeRelationsReferenceRecord item) =>
        new(item.Id, item.Code, item.Name, item.Description, item.IsActive,
            item.CreatedAtUtc, item.UpdatedAtUtc, item.RowVersion);
}
