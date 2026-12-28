using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Recruitment.Application;
using Recruitment.Infrastructure.Persistence;

namespace Recruitment.Infrastructure;

internal sealed class CandidateSelectionRecoveryWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<CandidateSelectionRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var repository = scope.ServiceProvider.GetRequiredService<IRecruitmentSelectionRepository>();
                var processor = scope.ServiceProvider.GetRequiredService<CandidateSelectionApprovalProcessor>();
                var due = await repository.DueApprovalsAsync(clock.GetUtcNow().UtcDateTime, 20, stoppingToken);
                foreach (var attempt in due)
                {
                    try { await processor.ProcessAsync(attempt.CompanyId, attempt.SelectionId, stoppingToken); }
                    catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogError(error, "Unable to resume candidate selection approval {SelectionId}.", attempt.SelectionId);
                    }
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Candidate selection approval recovery failed.");
            }
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        }
    }
}
