using System.ComponentModel.DataAnnotations;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public static class PersonnelManagementPermissions
{
    public const string ContractTypesRead = "personnel.contract-types.read";
    public const string ContractTypesManage = "personnel.contract-types.manage";
    public const string MovementTypesRead = "personnel.movement-types.read";
    public const string MovementTypesManage = "personnel.movement-types.manage";
    public const string ContractsRead = "personnel.contracts.read";
    public const string ContractsManage = "personnel.contracts.manage";
    public const string MovementsRead = "personnel.movements.read";
    public const string MovementsManage = "personnel.movements.manage";
    public const string OverviewRead = "personnel.overview.read";
    public const string HistoryRead = "personnel.history.read";
}

public static class PersonnelWriteResources
{
    public const string ReferenceData = "ReferenceData";
    public const string Contracts = "Contracts";
    public const string Movements = "Movements";
}

public sealed record PersonnelActor(Guid CompanyId, Guid UserId);

public interface IPersonnelAccess
{
    PersonnelActor RequireCompany(string permission, bool write);
    Guid[] RequireReadCompanies(string permission, bool allowGroupCrossCompany);
    void RequireTargetCompany(Guid targetCompanyId, string permission, bool write);
    Guid[] AuthorizedCompanyIds(string permission, bool write);
}

public sealed record PersonnelReferenceTypeResponse(Guid Id, string Code, string Name, string? Description,
    bool IsActive, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record PersonnelReferenceTypeInput([Required] string Code, [Required] string Name,
    string? Description, bool IsActive, byte[]? RowVersion);

public sealed record PersonnelReferenceTypeStatusInput([Required] bool? IsActive, [Required] byte[] RowVersion);

public interface IPersonnelReferenceRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);

    Task<ContractType[]> ListContractTypesAsync(Guid companyId, CancellationToken ct);
    Task<ContractType?> GetContractTypeAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> ContractTypeCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct);
    void AddContractType(ContractType contractType);

    Task<EmployeeMovementType[]> ListMovementTypesAsync(Guid companyId, CancellationToken ct);
    Task<EmployeeMovementType?> GetMovementTypeAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> MovementTypeCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct);
    void AddMovementType(EmployeeMovementType movementType);
}

internal static class PersonnelReferenceValidation
{
    internal static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null) throw new ArgumentException("The row version is required.");
        if (!current.SequenceEqual(supplied))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    internal static void Apply(PersonnelReferenceRecord target, PersonnelReferenceTypeInput input)
    {
        target.Code = input.Code;
        target.Name = input.Name;
        target.Description = input.Description;
        target.IsActive = input.IsActive;
        target.Validate();
    }

    internal static PersonnelReferenceTypeResponse Describe(PersonnelReferenceRecord record) =>
        new(record.Id, record.Code, record.Name, record.Description, record.IsActive,
            record.CreatedAtUtc, record.UpdatedAtUtc, record.RowVersion);
}
