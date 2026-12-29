using Microsoft.EntityFrameworkCore;
using Performance.Application;
using Performance.Domain;

namespace Performance.Infrastructure;

internal sealed class ImprovementPlanRepository(PerformanceDbContext db) : IImprovementPlans
{
    public Task<ImprovementPlan[]> ListAsync(Guid company, Guid? employee, Guid? supervisor, bool publishedOnly, CancellationToken ct) =>
        db.ImprovementPlans.AsNoTracking().Where(x => x.CompanyId == company && (!employee.HasValue || x.EmployeeId == employee) &&
            (!supervisor.HasValue || x.SupervisorEmployeeId == supervisor) && (!publishedOnly || x.ActivatedAtUtc.HasValue))
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.EmployeeName).ToArrayAsync(ct);

    public Task<ImprovementPlan?> FindAsync(Guid company, Guid id, CancellationToken ct) =>
        db.ImprovementPlans.SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<ImprovementPlan?> FindCreationAsync(Guid company, Guid key, CancellationToken ct) =>
        db.ImprovementPlans.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company && x.CreationKey == key, ct);

    public Task<ImprovementPlanEvent[]> HistoryAsync(Guid company, Guid id, CancellationToken ct) =>
        db.ImprovementPlanEvents.AsNoTracking().Where(x => x.CompanyId == company && x.PlanId == id)
            .OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id).ToArrayAsync(ct);

    public void Add(ImprovementPlan plan) => db.ImprovementPlans.Add(plan);
    public void Add(ImprovementPlanEvent audit) => db.ImprovementPlanEvents.Add(audit);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
