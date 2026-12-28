using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class DisciplinaryActionRepository(
    EmployeeRelationsDbContext db,
    EmployeeRelationsWriteTransaction transaction) : IDisciplinaryActionRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);
    public Task<DisciplinaryAction[]> ListAsync(Guid companyId, Guid? employeeId, CancellationToken ct) =>
        db.DisciplinaryActions.AsNoTracking().Include(x => x.History)
            .Where(x => x.CompanyId == companyId && (!employeeId.HasValue || x.EmployeeId == employeeId))
            .OrderByDescending(x => x.EffectiveDate).ToArrayAsync(ct);
    public Task<DisciplinaryAction?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<DisciplinaryAction> query = db.DisciplinaryActions.Include(x => x.History);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }
    public Task<bool> ActionNumberExistsAsync(Guid companyId, string actionNumber, Guid? exceptId, CancellationToken ct) =>
        db.DisciplinaryActions.AnyAsync(x => x.CompanyId == companyId && x.ActionNumber == actionNumber &&
            (exceptId == null || x.Id != exceptId));
    public void Add(DisciplinaryAction item) => db.DisciplinaryActions.Add(item);
    public void AddHistory(DisciplinaryActionHistory history) => db.DisciplinaryActionHistories.Add(history);
    public Task<string?> ActionTypeCodeAsync(Guid companyId, Guid actionTypeId, CancellationToken ct) =>
        db.DisciplinaryActionTypes.AsNoTracking()
            .Where(x => x.CompanyId == companyId && x.Id == actionTypeId && x.IsActive)
            .Select(x => x.Code).SingleOrDefaultAsync(ct);
}
