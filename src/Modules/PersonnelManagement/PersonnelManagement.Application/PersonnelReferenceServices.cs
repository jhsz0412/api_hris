using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed class ContractTypeService(IPersonnelAccess access, IPersonnelReferenceRepository repository)
{
    public async Task<PersonnelReferenceTypeResponse[]> ListAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractTypesRead, write: false);
        var items = await repository.ListContractTypesAsync(actor.CompanyId, ct);
        return items.Select(PersonnelReferenceValidation.Describe).ToArray();
    }

    public async Task<PersonnelReferenceTypeResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractTypesRead, write: false);
        var item = await repository.GetContractTypeAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Contract type not found.");
        return PersonnelReferenceValidation.Describe(item);
    }

    public async Task<PersonnelReferenceTypeResponse> SaveAsync(Guid? id, PersonnelReferenceTypeInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractTypesManage, write: true);
        ArgumentNullException.ThrowIfNull(input);
        var saved = await repository.WriteAsync(actor.CompanyId, PersonnelWriteResources.ReferenceData, async () =>
        {
            ContractType? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetContractTypeAsync(actor.CompanyId, key, track: true, ct)
                    ?? throw new KeyNotFoundException("Contract type not found.");
                PersonnelReferenceValidation.CheckVersion(existing.RowVersion, input.RowVersion);
            }

            var item = existing ?? new ContractType { CompanyId = actor.CompanyId };
            PersonnelReferenceValidation.Apply(item, input);
            if (await repository.ContractTypeCodeExistsAsync(actor.CompanyId, item.NormalizedCode, id, ct))
                throw new InvalidOperationException("A contract type with this code already exists.");
            if (existing is null) repository.AddContractType(item);
            return item;
        }, ct);
        return PersonnelReferenceValidation.Describe(saved);
    }

    public async Task<PersonnelReferenceTypeResponse> SetStatusAsync(Guid id, PersonnelReferenceTypeStatusInput input,
        CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractTypesManage, write: true);
        ArgumentNullException.ThrowIfNull(input);
        var active = input.IsActive ?? throw new ArgumentException("An active status is required.");
        var saved = await repository.WriteAsync(actor.CompanyId, PersonnelWriteResources.ReferenceData, async () =>
        {
            var item = await repository.GetContractTypeAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Contract type not found.");
            PersonnelReferenceValidation.CheckVersion(item.RowVersion, input.RowVersion);
            item.IsActive = active;
            return item;
        }, ct);
        return PersonnelReferenceValidation.Describe(saved);
    }
}

public sealed class EmployeeMovementTypeService(IPersonnelAccess access, IPersonnelReferenceRepository repository)
{
    public async Task<PersonnelReferenceTypeResponse[]> ListAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementTypesRead, write: false);
        var items = await repository.ListMovementTypesAsync(actor.CompanyId, ct);
        return items.Select(PersonnelReferenceValidation.Describe).ToArray();
    }

    public async Task<PersonnelReferenceTypeResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementTypesRead, write: false);
        var item = await repository.GetMovementTypeAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Movement type not found.");
        return PersonnelReferenceValidation.Describe(item);
    }

    public async Task<PersonnelReferenceTypeResponse> SaveAsync(Guid? id, PersonnelReferenceTypeInput input, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementTypesManage, write: true);
        ArgumentNullException.ThrowIfNull(input);
        var saved = await repository.WriteAsync(actor.CompanyId, PersonnelWriteResources.ReferenceData, async () =>
        {
            EmployeeMovementType? existing = null;
            if (id is Guid key)
            {
                existing = await repository.GetMovementTypeAsync(actor.CompanyId, key, track: true, ct)
                    ?? throw new KeyNotFoundException("Movement type not found.");
                PersonnelReferenceValidation.CheckVersion(existing.RowVersion, input.RowVersion);
            }

            var item = existing ?? new EmployeeMovementType { CompanyId = actor.CompanyId };
            PersonnelReferenceValidation.Apply(item, input);
            if (await repository.MovementTypeCodeExistsAsync(actor.CompanyId, item.NormalizedCode, id, ct))
                throw new InvalidOperationException("A movement type with this code already exists.");
            if (existing is null) repository.AddMovementType(item);
            return item;
        }, ct);
        return PersonnelReferenceValidation.Describe(saved);
    }

    public async Task<PersonnelReferenceTypeResponse> SetStatusAsync(Guid id, PersonnelReferenceTypeStatusInput input,
        CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementTypesManage, write: true);
        ArgumentNullException.ThrowIfNull(input);
        var active = input.IsActive ?? throw new ArgumentException("An active status is required.");
        var saved = await repository.WriteAsync(actor.CompanyId, PersonnelWriteResources.ReferenceData, async () =>
        {
            var item = await repository.GetMovementTypeAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Movement type not found.");
            PersonnelReferenceValidation.CheckVersion(item.RowVersion, input.RowVersion);
            item.IsActive = active;
            return item;
        }, ct);
        return PersonnelReferenceValidation.Describe(saved);
    }
}
