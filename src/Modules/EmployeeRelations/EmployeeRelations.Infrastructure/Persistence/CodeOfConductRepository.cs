using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class CodeOfConductRepository(
    EmployeeRelationsDbContext db,
    EmployeeRelationsWriteTransaction transaction) : ICodeOfConductRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);

    public Task<ConductPolicy[]> ListPoliciesAsync(Guid companyId, CancellationToken ct) =>
        db.ConductPolicies.AsNoTracking().Include(x => x.Versions).Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<ConductPolicy?> GetPolicyAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<ConductPolicy> query = db.ConductPolicies.Include(x => x.Versions);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> PolicyCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.ConductPolicies.AnyAsync(x => x.CompanyId == companyId && x.NormalizedCode == normalizedCode &&
            (exceptId == null || x.Id != exceptId), ct);

    public void AddPolicy(ConductPolicy policy) => db.ConductPolicies.Add(policy);
    public void AddPolicyVersion(ConductPolicyVersion version) => db.ConductPolicyVersions.Add(version);

    public Task<ViolationCategory[]> ListCategoriesAsync(Guid companyId, CancellationToken ct) =>
        db.ViolationCategories.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<ViolationCategory?> GetCategoryAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<ViolationCategory> query = db.ViolationCategories;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> CategoryCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.ViolationCategories.AnyAsync(x => x.CompanyId == companyId && x.NormalizedCode == normalizedCode &&
            (exceptId == null || x.Id != exceptId), ct);
    public void AddCategory(ViolationCategory category) => db.ViolationCategories.Add(category);

    public Task<PolicyOffense[]> ListOffensesAsync(Guid companyId, Guid? categoryId, CancellationToken ct) =>
        db.PolicyOffenses.AsNoTracking()
            .Where(x => x.CompanyId == companyId && (!categoryId.HasValue || x.ViolationCategoryId == categoryId))
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<PolicyOffense?> GetOffenseAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<PolicyOffense> query = db.PolicyOffenses;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public Task<bool> OffenseCodeExistsAsync(Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct) =>
        db.PolicyOffenses.AnyAsync(x => x.CompanyId == companyId && x.NormalizedCode == normalizedCode &&
            (exceptId == null || x.Id != exceptId), ct);
    public void AddOffense(PolicyOffense offense) => db.PolicyOffenses.Add(offense);
}
