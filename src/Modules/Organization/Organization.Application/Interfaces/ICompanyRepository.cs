using Organization.Domain.Entities;

namespace Organization.Application.Interfaces;

public interface ICompanyRepository
{
    // Discovery intentionally ignores the selected-company filter; the service checks membership.
    Task<List<Company>> DiscoverAsync(bool activeOnly, CancellationToken ct);
    Task<Company?> FindAsync(Guid id, CancellationToken ct);
    Task<bool> CodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct);
    Task<bool> IsReferencedAsync(Guid id, CancellationToken ct);
    void Add(Company company);
    void Remove(Company company);
    Task SaveAsync(CancellationToken ct);
}
