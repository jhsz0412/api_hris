using Microsoft.EntityFrameworkCore;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure.Persistence;

internal sealed class EmploymentContractRepository(
    PersonnelManagementDbContext db,
    PersonnelWriteTransaction transaction) : IEmploymentContractRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        return transaction.RunAsync(companyId, resource, change, ct);
    }

    public Task<EmploymentContract[]> ListAsync(Guid companyId, CancellationToken ct) =>
        db.EmploymentContracts.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.ContractNumber).ThenBy(x => x.Id)
            .ToArrayAsync(ct);

    public Task<EmploymentContract?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<EmploymentContract> query = db.EmploymentContracts;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> ContractNumberExistsAsync(Guid companyId, string normalizedContractNumber, Guid? exceptId,
        CancellationToken ct) =>
        db.EmploymentContracts.AnyAsync(x => x.CompanyId == companyId &&
            x.NormalizedContractNumber == normalizedContractNumber &&
            (exceptId == null || x.Id != exceptId), ct);

    public void Add(EmploymentContract contract) => db.EmploymentContracts.Add(contract);

    public void Remove(EmploymentContract contract) => db.EmploymentContracts.Remove(contract);
}
