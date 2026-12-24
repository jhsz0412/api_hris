using Identity.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Identity.Infrastructure.Security;

internal sealed class ClientMetadataRetentionWorker(
    IServiceScopeFactory scopes,
    IdentitySettings settings,
    TimeProvider clock,
    ILogger<ClientMetadataRetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            await ScrubOnceAsync(stoppingToken);
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken)) break;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    internal async Task ScrubOnceAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
            var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-settings.ClientMetadataRetentionDays);
            await repository.ScrubExpiredClientMetadataAsync(cutoff, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogWarning("Session client metadata retention cleanup skipped: {Type}", ex.GetType().Name);
        }
    }
}
