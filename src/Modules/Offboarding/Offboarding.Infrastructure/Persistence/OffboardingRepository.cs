using Microsoft.EntityFrameworkCore;
using Offboarding.Application;
using Offboarding.Domain;

namespace Offboarding.Infrastructure.Persistence;

internal sealed class OffboardingRepository(OffboardingDbContext db) : IOffboardingRepository
{
    public Task<OffboardingCase[]> ListAsync(Guid company, Guid? employee, bool tasks, CancellationToken ct)
    {
        var records = db.Cases.AsNoTracking().Include(x => x.Obligations)
            .Where(x => x.CompanyId == company && (!employee.HasValue || x.EmployeeId == employee));
        if (tasks) records = records.Include(x => x.Tasks).AsSplitQuery();
        return records.OrderByDescending(x => x.EffectiveDate).ThenBy(x => x.Id).ToArrayAsync(ct);
    }

    public Task<OffboardingCase[]> DueForExecutionAsync(Guid company, DateOnly today, CancellationToken ct)
    {
        return db.Cases.AsNoTracking().Include(x => x.Tasks).Include(x => x.Obligations).AsSplitQuery()
            .Where(x => x.CompanyId == company && x.Status == OffboardingCaseState.PendingExecution &&
                x.EffectiveDate <= today)
            .OrderBy(x => x.EffectiveDate).ThenBy(x => x.Id).ToArrayAsync(ct);
    }

    public async Task<OffboardingCase?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct)
    {
        var item = await (track ? db.Cases : db.Cases.AsNoTracking()).Include(x => x.Tasks).Include(x => x.History)
            .Include(x => x.Obligations).AsSplitQuery()
            .SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);
        if (item is null) return null;
        var interview = await (track ? db.ExitInterviews : db.ExitInterviews.AsNoTracking())
            .SingleOrDefaultAsync(x => x.CompanyId == company && x.CaseId == id, ct);
        if (interview is not null) item.AttachExitInterview(interview);
        return item;
    }

    public void Add(OffboardingCase item) => db.Cases.Add(item);
    public void AddInterview(ExitInterview item) => db.ExitInterviews.Add(item);
    public void AddObligation(OffboardingObligation item) => db.Obligations.Add(item);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
