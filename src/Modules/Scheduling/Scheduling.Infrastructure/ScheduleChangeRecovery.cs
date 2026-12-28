using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Scheduling.Application;

namespace Scheduling.Infrastructure;

internal sealed class ScheduleChangeRecovery(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ScheduleChangeRecovery> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var lookup = scopes.CreateAsyncScope();
                var store = lookup.ServiceProvider.GetRequiredService<ISchedulingStore>();
                foreach (var item in await store.DueChangesAsync(clock.GetUtcNow().UtcDateTime, ct))
                {
                    await using var run = scopes.CreateAsyncScope();
                    try
                    {
                        using var company = run.ServiceProvider.GetRequiredService<IScheduleChangeBackgroundCompany>().Enter(item.Company);
                        await run.ServiceProvider.GetRequiredService<ScheduleChangeProcessor>().ProcessAsync(item.Company, item.Application, ct);
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning("Schedule change {ApplicationId} recovery failed with {ErrorType}.", item.Application, error.GetType().Name);
                    }
                }
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Schedule change recovery scan failed with {ErrorType}.", error.GetType().Name);
            }
        }
    }
}
