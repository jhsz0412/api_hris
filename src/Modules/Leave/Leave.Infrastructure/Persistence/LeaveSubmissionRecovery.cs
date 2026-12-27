using Leave.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveSubmissionRecovery(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<LeaveSubmissionRecovery> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await RecoverAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogWarning("Leave submission recovery scan failed with {ErrorType}.", error.GetType().Name); }
        }
    }

    private async Task RecoverAsync(CancellationToken ct)
    {
        await using var lookup = scopes.CreateAsyncScope();
        var db = lookup.ServiceProvider.GetRequiredService<LeaveDbContext>();
        var now = clock.GetUtcNow().UtcDateTime;
        var due = await db.SubmissionIntents.AsNoTracking().Where(intent => intent.RequestId == null &&
            intent.FinishedAtUtc == null && intent.NextAttemptAtUtc <= now).OrderBy(intent => intent.NextAttemptAtUtc)
            .ThenBy(intent => intent.Key).Select(intent => new { intent.CompanyId, intent.Key }).Take(25).ToArrayAsync(ct);
        foreach (var intent in due)
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ILeaveRecoveryCompany>().Select(intent.CompanyId);
            try
            {
                await scope.ServiceProvider.GetRequiredService<LeaveSubmissionProcessor>().ProcessAsync(intent.CompanyId, intent.Key, ct);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Leave submission {SubmissionKey} recovery failed with {ErrorType}.", intent.Key, error.GetType().Name);
            }
        }
    }
}
