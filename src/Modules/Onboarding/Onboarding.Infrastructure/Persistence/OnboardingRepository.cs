using Microsoft.EntityFrameworkCore;
using Onboarding.Application;
using Onboarding.Domain;

namespace Onboarding.Infrastructure.Persistence;

internal sealed class OnboardingRepository(OnboardingDbContext db) : IOnboardingRepository
{
    public Task<OnboardingRecord[]> ListAsync(Guid companyId, CancellationToken ct) =>
        db.Records.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.Id).ToArrayAsync(ct);

    public Task<OnboardingRecord[]> ForEmploymentAsync(Guid companyId, Guid employeeId, CancellationToken ct) =>
        db.Records.AsNoTracking().Include(x => x.Tasks)
            .Where(x => x.CompanyId == companyId && x.EmployeeId == employeeId)
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.Id).ToArrayAsync(ct);

    public Task<OnboardingRecord?> FindAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        var records = track ? db.Records : db.Records.AsNoTracking();
        return records.Include(x => x.Tasks).Include(x => x.History).AsSplitQuery().SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }

    public void Add(OnboardingRecord record) => db.Records.Add(record);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
