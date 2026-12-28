using System.ComponentModel.DataAnnotations;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed record PersonnelEmployeeRecord(Guid Id, string EmployeeNumber, string Name, bool IsArchived);
public sealed record PersonnelEmployeeOption(Guid Id, string EmployeeNumber, string Name);
public sealed record EmploymentContractTypeOption(Guid Id, string Code, string Name);
public sealed record EmploymentContractOptions(PersonnelEmployeeOption[] Employees,
    EmploymentContractTypeOption[] ContractTypes);

public interface IPersonnelEmployeeDirectory
{
    Task<PersonnelEmployeeRecord[]> ListAsync(Guid companyId, bool includeArchived, CancellationToken ct);
    Task<PersonnelEmployeeRecord[]> FindAsync(Guid companyId, Guid[] employeeIds, CancellationToken ct);
}

public sealed record EmploymentContractResponse(Guid Id, string ContractNumber, Guid EmployeeId, string EmployeeName,
    string EmployeeNumber, Guid ContractTypeId, string ContractTypeName, string ContractTypeCode, DateOnly StartDate,
    DateOnly? EndDate, DateOnly? ProbationStartDate, DateOnly? ProbationEndDate, string? Notes, string Status,
    DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record EmploymentContractInput([Required] string ContractNumber, Guid EmployeeId, Guid ContractTypeId,
    DateOnly StartDate, DateOnly? EndDate, DateOnly? ProbationStartDate, DateOnly? ProbationEndDate, string? Notes,
    byte[]? RowVersion);

public interface IEmploymentContractRepository
{
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);

    Task<EmploymentContract[]> ListAsync(Guid companyId, CancellationToken ct);
    Task<EmploymentContract?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> ContractNumberExistsAsync(Guid companyId, string normalizedContractNumber, Guid? exceptId,
        CancellationToken ct);
    void Add(EmploymentContract contract);
    void Remove(EmploymentContract contract);
}
