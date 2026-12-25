using Identity.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Identity.Infrastructure.Security;

internal sealed class AuditRetentionWorker(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<AuditRetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            await PurgeOnceAsync(stoppingToken);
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

    internal async Task<int> PurgeOnceAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IIdentityRepository>();
            var policy = await repository.AuditRetentionPolicyAsync(ct);
            if (policy is null || !policy.IsEnabled) return 0;
            var now = clock.GetUtcNow().UtcDateTime;
            var cutoff = policy.Cutoff(now);
            var removed = await repository.PurgeAuditAsync(cutoff, false, ct);
            if (removed > 0)
            {
                policy.RecordCleanup(now, removed);
                repository.Audit("AuditRetentionCleanup", null,
                    $"Deleted {removed} entries older than {policy.RetentionValue} {policy.RetentionUnit}");
            }
            await repository.SaveAsync(ct);
            return removed;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return 0;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Audit retention cleanup skipped: {Type}", ex.GetType().Name);
            return 0;
        }
    }
}
