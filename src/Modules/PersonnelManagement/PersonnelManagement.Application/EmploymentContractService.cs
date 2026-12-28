using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed class EmploymentContractService(
    IPersonnelAccess access,
    IEmploymentContractRepository contracts,
    IPersonnelReferenceRepository references,
    IPersonnelEmployeeDirectory employees)
{
    public async Task<EmploymentContractOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, write: false);
        var contractTypes = await references.ListContractTypesAsync(actor.CompanyId, ct);
        var employeeRecords = await employees.ListAsync(actor.CompanyId, includeArchived: false, ct);
        return new(
            employeeRecords.Select(employee =>
                new PersonnelEmployeeOption(employee.Id, employee.EmployeeNumber, employee.Name)).ToArray(),
            contractTypes.Where(type => type.IsActive)
                .Select(type => new EmploymentContractTypeOption(type.Id, type.Code, type.Name)).ToArray());
    }

    public async Task<EmploymentContractResponse[]> ListAsync(CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, write: false);
        var items = await contracts.ListAsync(actor.CompanyId, ct);
        var employeeIds = items.Select(item => item.EmployeeId).Distinct().ToArray();
        var employeeMap = employeeIds.Length == 0
            ? new Dictionary<Guid, PersonnelEmployeeRecord>()
            : (await employees.FindAsync(actor.CompanyId, employeeIds, ct)).ToDictionary(employee => employee.Id);
        var typeMap = (await references.ListContractTypesAsync(actor.CompanyId, ct))
            .ToDictionary(type => type.Id);
        return items.Select(item => Describe(item, employeeMap.GetValueOrDefault(item.EmployeeId),
            typeMap.GetValueOrDefault(item.ContractTypeId))).ToArray();
    }

    public async Task<EmploymentContractResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, write: false);
        var item = await contracts.GetAsync(actor.CompanyId, id, track: false, ct)
            ?? throw new KeyNotFoundException("Employment contract not found.");
        var employee = (await employees.FindAsync(actor.CompanyId, [item.EmployeeId], ct)).SingleOrDefault();
        var contractType = await references.GetContractTypeAsync(actor.CompanyId, item.ContractTypeId, track: false, ct);
        return Describe(item, employee, contractType);
    }

    public async Task<EmploymentContractResponse> SaveAsync(Guid? id, EmploymentContractInput input,
        CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, write: true);
        ArgumentNullException.ThrowIfNull(input);
        var saved = await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            EmploymentContract? existing = null;
            if (id is Guid key)
            {
                existing = await contracts.GetAsync(actor.CompanyId, key, track: true, ct)
                    ?? throw new KeyNotFoundException("Employment contract not found.");
                existing.EnsureDraft();
                PersonnelReferenceValidation.CheckVersion(existing.RowVersion, input.RowVersion);
            }

            var employee = (await employees.FindAsync(actor.CompanyId, [input.EmployeeId], ct)).SingleOrDefault();
            if (employee is null || employee.IsArchived)
                throw new ArgumentException("Select an active employee in the selected company.");
            var contractType = await references.GetContractTypeAsync(actor.CompanyId, input.ContractTypeId,
                track: false, ct)
                ?? throw new ArgumentException("Select a contract type from the selected company.");
            if (!contractType.IsActive)
                throw new ArgumentException("Inactive contract types cannot be used.");

            var item = existing ?? new EmploymentContract { CompanyId = actor.CompanyId };
            item.ApplyDraft(input.ContractNumber, input.EmployeeId, input.ContractTypeId, input.StartDate,
                input.EndDate, input.ProbationStartDate, input.ProbationEndDate, input.Notes);
            if (await contracts.ContractNumberExistsAsync(actor.CompanyId, item.NormalizedContractNumber, id, ct))
                throw new InvalidOperationException("An employment contract with this contract number already exists.");
            if (existing is null) contracts.Add(item);
            return item;
        }, ct);
        var savedEmployee = (await employees.FindAsync(actor.CompanyId, [saved.EmployeeId], ct)).SingleOrDefault();
        var savedType = await references.GetContractTypeAsync(actor.CompanyId, saved.ContractTypeId, track: false, ct);
        return Describe(saved, savedEmployee, savedType);
    }

    public async Task DeleteAsync(Guid id, byte[]? rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsManage, write: true);
        await contracts.WriteAsync(actor.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            var item = await contracts.GetAsync(actor.CompanyId, id, track: true, ct)
                ?? throw new KeyNotFoundException("Employment contract not found.");
            item.EnsureDraft();
            PersonnelReferenceValidation.CheckVersion(item.RowVersion, rowVersion);
            contracts.Remove(item);
            return true;
        }, ct);
    }

    private static EmploymentContractResponse Describe(EmploymentContract contract,
        PersonnelEmployeeRecord? employee, ContractType? type) =>
        new(contract.Id, contract.ContractNumber, contract.EmployeeId, employee?.Name ?? string.Empty,
            employee?.EmployeeNumber ?? string.Empty, contract.ContractTypeId, type?.Name ?? string.Empty,
            type?.Code ?? string.Empty, contract.StartDate, contract.EndDate, contract.ProbationStartDate,
            contract.ProbationEndDate, contract.Notes, contract.Status.ToString(), contract.CreatedAtUtc,
            contract.UpdatedAtUtc, contract.RowVersion);
}
