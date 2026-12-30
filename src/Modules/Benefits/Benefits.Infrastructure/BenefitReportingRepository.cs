using Benefits.Application;
using Benefits.Domain;
using Microsoft.EntityFrameworkCore;

namespace Benefits.Infrastructure;

internal sealed class BenefitReportingRepository(BenefitsDbContext db) : IBenefitOverviewStore, IBenefitHandoffStore
{
    public Task<BenefitUtilizationRow[]> UtilizationAsync(Guid company, DateOnly start, DateOnly end, CancellationToken ct) =>
        (from entry in db.LedgerEntries.AsNoTracking()
         join entitlement in db.Entitlements.AsNoTracking()
             on new { entry.CompanyId, Id = entry.EntitlementId } equals new { entitlement.CompanyId, entitlement.Id }
         where entry.CompanyId == company && entry.EffectiveDate >= start && entry.EffectiveDate <= end &&
             (entry.EntryType == BenefitLedgerEntryType.Utilization || entry.EntryType == BenefitLedgerEntryType.Reversal)
         select new BenefitUtilizationRow(entry.EnrollmentId, entitlement.Unit, entry.EffectiveDate,
             entry.EntryType == BenefitLedgerEntryType.Reversal ? -entry.Amount : entry.Amount)).ToArrayAsync(ct);

    public Task<BenefitHandoff[]> HandoffsAsync(Guid company, CancellationToken ct) =>
        db.Handoffs.AsNoTracking().Where(x => x.CompanyId == company).ToArrayAsync(ct);

    public Task<BenefitHandoff?> LatestAsync(Guid company, BenefitHandoffKind kind, Guid source, CancellationToken ct) =>
        db.Handoffs.AsNoTracking().Where(x => x.CompanyId == company && x.Kind == kind && x.SourceId == source)
            .OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);

    public Task<BenefitEntitlementPeriod?> PeriodAsync(Guid company, Guid id, CancellationToken ct) =>
        db.EntitlementPeriods.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public void Add(BenefitHandoff handoff) => db.Handoffs.Add(handoff);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
