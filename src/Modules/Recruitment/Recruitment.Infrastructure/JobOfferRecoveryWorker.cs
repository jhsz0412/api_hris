using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Recruitment.Application;
using Recruitment.Infrastructure.Persistence;

namespace Recruitment.Infrastructure;

internal sealed class JobOfferRecoveryWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<JobOfferRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var offers = scope.ServiceProvider.GetRequiredService<IJobOfferRepository>();
                var processor = scope.ServiceProvider.GetRequiredService<JobOfferApprovalProcessor>();
                var service = scope.ServiceProvider.GetRequiredService<JobOfferService>();
                var due = await offers.DueApprovalsAsync(clock.GetUtcNow().UtcDateTime, 20, stoppingToken);
                foreach (var offer in due)
                {
                    try { await processor.ProcessAsync(offer.CompanyId, offer.Id, stoppingToken); }
                    catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError(error, "Unable to resume job offer approval {OfferId}.", offer.Id);
                    }
                }
                var throughDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(1);
                var expired = await offers.DueExpiryAsync(throughDate, 100, stoppingToken);
                foreach (var offer in expired)
                {
                    try { await service.ExpireIfDueAsync(offer.CompanyId, offer.Id, stoppingToken); }
                    catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError(error, "Unable to expire job offer {OfferId}.", offer.Id);
                    }
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Job offer approval recovery failed.");
            }
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        }
    }
}
