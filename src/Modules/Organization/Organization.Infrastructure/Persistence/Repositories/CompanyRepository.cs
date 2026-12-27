using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Repositories;

public sealed class CompanyRepository(OrganizationDbContext db) : ICompanyRepository
{
    public Task<List<Company>> DiscoverAsync(bool activeOnly, CancellationToken ct) =>
        db.Companies.IgnoreQueryFilters().AsNoTracking().Where(c => !activeOnly || c.IsActive).OrderBy(c => c.DisplayName).ToListAsync(ct);
    public Task<Company?> FindAsync(Guid id, CancellationToken ct) => db.Companies.IgnoreQueryFilters().SingleOrDefaultAsync(c => c.Id == id, ct);
    public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct) =>
        db.Companies.IgnoreQueryFilters().AnyAsync(c => c.NormalizedCode == code && c.Id != exceptId, ct);
    public async Task<bool> IsReferencedAsync(Guid id, CancellationToken ct)
    {
        foreach (var type in db.Model.GetEntityTypes().Where(t => typeof(ICompanyOwned).IsAssignableFrom(t.ClrType)))
            if (await (Task<bool>)GetType().GetMethod(nameof(HasRows), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(type.ClrType).Invoke(this, [id, ct])!) return true;
        return await db.AuditLogs.IgnoreQueryFilters().AnyAsync(a => EF.Property<Guid?>(a, "CompanyId") == id, ct);
    }
    private Task<bool> HasRows<T>(Guid id, CancellationToken ct) where T : class, ICompanyOwned =>
        db.Set<T>().IgnoreQueryFilters().AnyAsync(e => e.CompanyId == id, ct);
    public void Add(Company company) => db.Companies.Add(company);
    public void Remove(Company company) => db.Companies.Remove(company);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
