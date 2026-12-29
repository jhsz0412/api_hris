using Microsoft.EntityFrameworkCore;
using Offboarding.Application;
using Offboarding.Domain;

namespace Offboarding.Infrastructure.Persistence;

internal sealed class SeparationRepository(OffboardingDbContext db) : ISeparationRepository
{
    public Task<SeparationRequest[]> ListAsync(Guid company, Guid? employee, CancellationToken ct) =>
        db.SeparationRequests.AsNoTracking().Where(x => x.CompanyId == company && (!employee.HasValue || x.EmployeeId == employee))
            .OrderByDescending(x => x.Requested).ThenBy(x => x.Id).ToArrayAsync(ct);

    public Task<SeparationRequest?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.SeparationRequests : db.SeparationRequests.AsNoTracking()).Include(x => x.History)
            .SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public async Task<(Guid Company, Guid Id)[]> DueAsync(DateTime now, CancellationToken ct) =>
        (await db.SeparationRequests.AsNoTracking().Where(x => x.NextAttemptUtc <= now)
            .OrderBy(x => x.NextAttemptUtc).ThenBy(x => x.Id).Take(25).Select(x => new { x.CompanyId, x.Id }).ToArrayAsync(ct))
        .Select(x => (x.CompanyId, x.Id)).ToArray();

    public void Add(SeparationRequest item) => db.SeparationRequests.Add(item);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
