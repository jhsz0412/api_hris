using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Overtime.Application;
using Overtime.Domain;

namespace Overtime.Infrastructure;

internal sealed class OvertimeCtoRecovery(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OvertimeCtoRecovery> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var batch = scopes.CreateAsyncScope();
                var db = batch.ServiceProvider.GetRequiredService<OvertimeDbContext>();
                var date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(1);
                var work = await db.Compensation.AsNoTracking().Where(x => x.Kind == OvertimeCompensationKind.Cto &&
                        !db.Compensation.Any(next => next.CompanyId == x.CompanyId && next.Id == x.Id && next.Version > x.Version) &&
                        (x.Status == OvertimeCompensationStatus.Pending || x.Status == OvertimeCompensationStatus.ReversalPending ||
                            x.Status == OvertimeCompensationStatus.Credited && x.ExpiresOn < date))
                    .OrderBy(x => x.RecordedAt).ThenBy(x => x.Id).Take(50)
                    .Select(x => new { x.CompanyId, x.VerificationId, x.Id }).ToArrayAsync(stoppingToken);
                foreach (var row in work)
                {
                    try
                    {
                        await using var item = scopes.CreateAsyncScope();
                        using var company = item.ServiceProvider.GetRequiredService<IOvertimeRecoveryCompany>().Enter(row.CompanyId);
                        await item.ServiceProvider.GetRequiredService<OvertimeCtoProcessor>()
                            .ProcessAsync(row.CompanyId, row.VerificationId, row.Id, stoppingToken);
                    }
                    catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning("CTO disposition {DispositionId} will retry after {ErrorType}.", row.Id, error.GetType().Name);
                    }
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("CTO recovery will retry after {ErrorType}.", error.GetType().Name);
            }
        }
    }
}
