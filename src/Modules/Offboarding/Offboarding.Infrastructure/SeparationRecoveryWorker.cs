using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Offboarding.Application;

namespace Offboarding.Infrastructure;

internal sealed class SeparationRecoveryWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<SeparationRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var query = scopes.CreateAsyncScope();
                var due = await query.ServiceProvider.GetRequiredService<ISeparationRepository>()
                    .DueAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);
                foreach (var (company, id) in due)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    using var context = scope.ServiceProvider.GetRequiredService<IOffboardingRecoveryCompany>().Enter(company);
                    await scope.ServiceProvider.GetRequiredService<SeparationApprovalProcessor>().ProcessAsync(company, id, stoppingToken);
                }
            }
            catch (DbUpdateConcurrencyException) { }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Separation approval recovery will retry after {ErrorType}.", ex.GetType().Name);
            }
        }
    }
}
