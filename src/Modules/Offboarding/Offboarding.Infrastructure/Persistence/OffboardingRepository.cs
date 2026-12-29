using Microsoft.EntityFrameworkCore;
using Offboarding.Application;
using Offboarding.Domain;

namespace Offboarding.Infrastructure.Persistence;

internal sealed class OffboardingRepository(OffboardingDbContext db) : IOffboardingRepository
{
    public Task<OffboardingCase[]> ListAsync(Guid company, Guid? employee, bool tasks, CancellationToken ct)
    {
        var records = db.Cases.AsNoTracking().Where(x => x.CompanyId == company && (!employee.HasValue || x.EmployeeId == employee));
        if (tasks) records = records.Include(x => x.Tasks).AsSplitQuery();
        return records.OrderByDescending(x => x.EffectiveDate).ThenBy(x => x.Id).ToArrayAsync(ct);
    }

    public Task<OffboardingCase?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.Cases : db.Cases.AsNoTracking()).Include(x => x.Tasks).Include(x => x.History).AsSplitQuery()
            .SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public void Add(OffboardingCase item) => db.Cases.Add(item);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
