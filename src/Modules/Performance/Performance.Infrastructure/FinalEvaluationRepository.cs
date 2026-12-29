using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Performance.Application;
using Performance.Domain;

namespace Performance.Infrastructure;

internal sealed class FinalEvaluationRepository(PerformanceDbContext db) : IFinalEvaluations
{
    public Task<FinalEvaluationResult[]> ResultsAsync(Guid company, Guid evaluation, bool releasedOnly, CancellationToken ct) =>
        db.FinalResults.AsNoTracking().Where(x => x.CompanyId == company && x.EvaluationId == evaluation &&
            (!releasedOnly || x.ReleasedAtUtc.HasValue)).OrderByDescending(x => x.Version).ToArrayAsync(ct);

    public Task<FinalEvaluationResult?> FindAsync(Guid company, Guid result, bool track, CancellationToken ct) =>
        (track ? db.FinalResults : db.FinalResults.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == result, ct);

    public async Task<PerformanceChoice[]> FinalizedChoicesAsync(Guid company, Guid employee, bool releasedOnly, CancellationToken ct)
    {
        var rows = await (from result in db.FinalResults.AsNoTracking()
                          join period in db.Periods.AsNoTracking() on new { result.CompanyId, Id = result.PeriodId } equals new { period.CompanyId, period.Id }
                          where result.CompanyId == company && result.EmployeeId == employee &&
                              (result.Status == PerformanceResultStatus.Finalized || result.ReleasedAtUtc.HasValue) &&
                              (!releasedOnly || result.ReleasedAtUtc.HasValue)
                          orderby result.ReviewedAtUtc descending
                          select new { result.Id, result.Version, period.Name }).ToArrayAsync(ct);
        return rows.Select(x => new PerformanceChoice(x.Id, $"{x.Name} · Final version {x.Version}")).ToArray();
    }

    public async Task<(Guid Company, Guid Result)[]> DueAsync(DateTime now, CancellationToken ct)
    {
        var result = await db.FinalResults.AsNoTracking().Where(x => x.NextAttemptUtc <= now)
            .OrderBy(x => x.NextAttemptUtc).ThenBy(x => x.Id).Take(50).Select(x => new { x.CompanyId, x.Id }).ToArrayAsync(ct);
        return result.Select(x => (x.CompanyId, x.Id)).ToArray();
    }

    public void Add(FinalEvaluationResult result) => db.FinalResults.Add(result);
}

internal sealed class PerformanceApprovalRecovery(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<PerformanceApprovalRecovery> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var batch = scopes.CreateAsyncScope();
                var due = await batch.ServiceProvider.GetRequiredService<IFinalEvaluations>()
                    .DueAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);
                foreach (var (company, result) in due)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    using var context = scope.ServiceProvider.GetRequiredService<IPerformanceRecoveryCompany>().Enter(company);
                    await scope.ServiceProvider.GetRequiredService<PerformanceApprovalProcessor>().ProcessAsync(company, result, stoppingToken);
                }
            }
            catch (DbUpdateConcurrencyException) { }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Performance approval recovery will retry after {ErrorType}.", error.GetType().Name);
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested) { return; }
        }
    }
}
