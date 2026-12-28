using Microsoft.EntityFrameworkCore;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure.Persistence;

internal sealed class PersonnelReferenceRepository(
    PersonnelManagementDbContext db,
    PersonnelWriteTransaction transaction) : IPersonnelReferenceRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        return transaction.RunAsync(companyId, resource, change, ct);
    }

    public Task<ContractType[]> ListContractTypesAsync(Guid companyId, CancellationToken ct) =>
        db.ContractTypes.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<ContractType?> GetContractTypeAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<ContractType> query = db.ContractTypes;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> ContractTypeCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId,
        CancellationToken ct) =>
        db.ContractTypes.AnyAsync(x => x.CompanyId == companyId && x.NormalizedCode == normalizedCode &&
            (exceptId == null || x.Id != exceptId), ct);

    public void AddContractType(ContractType contractType) => db.ContractTypes.Add(contractType);

    public Task<EmployeeMovementType[]> ListMovementTypesAsync(Guid companyId, CancellationToken ct) =>
        db.EmployeeMovementTypes.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<EmployeeMovementType?> GetMovementTypeAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<EmployeeMovementType> query = db.EmployeeMovementTypes;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> MovementTypeCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId,
        CancellationToken ct) =>
        db.EmployeeMovementTypes.AnyAsync(x => x.CompanyId == companyId && x.NormalizedCode == normalizedCode &&
            (exceptId == null || x.Id != exceptId), ct);

    public void AddMovementType(EmployeeMovementType movementType) => db.EmployeeMovementTypes.Add(movementType);
}
