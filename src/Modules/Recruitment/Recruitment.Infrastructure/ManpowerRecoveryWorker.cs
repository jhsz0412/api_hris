using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Recruitment.Application;
using Recruitment.Infrastructure.Persistence;

namespace Recruitment.Infrastructure;

internal sealed class ManpowerRecoveryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ManpowerRecoveryWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
                var processor = scope.ServiceProvider.GetRequiredService<ManpowerApprovalProcessor>();
                var companies = scope.ServiceProvider.GetRequiredService<IManpowerRecoveryCompany>();
                var now = clock.GetUtcNow().UtcDateTime;
                var due = await db.ManpowerRequests.AsNoTracking().Where(x => x.NextAttemptUtc <= now)
                    .OrderBy(x => x.NextAttemptUtc).ThenBy(x => x.Id).Take(25).Select(x => new { x.CompanyId, x.Id }).ToArrayAsync(ct);
                foreach (var item in due)
                {
                    try
                    {
                        using var company = companies.Enter(item.CompanyId);
                        await processor.ProcessAsync(item.CompanyId, item.Id, ct);
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning("Manpower approval retry failed for request {RequestId} with {ErrorType}.", item.Id, error.GetType().Name);
                    }
                }
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Manpower approval recovery failed with {ErrorType}.", error.GetType().Name);
            }
        }
    }
}
