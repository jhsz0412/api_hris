using EmployeeRelations.Application;
using EmployeeRelations.Infrastructure.Persistence;
using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EmployeeRelations.Infrastructure;

public sealed class EmployeeRelationsApprovalRecoveryWorker(IServiceScopeFactory scopes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<EmployeeRelationsDbContext>();
                var noticeProcessor = scope.ServiceProvider.GetRequiredService<NoticeToExplainSubmissionProcessor>();
                var decisionProcessor = scope.ServiceProvider.GetRequiredService<NoticeOfDecisionSubmissionProcessor>();

                foreach (var notice in await db.NoticeToExplains.AsNoTracking()
                    .Where(x => x.Status == NoticeToExplainStatus.PendingAuthorization)
                    .ToArrayAsync(stoppingToken))
                {
                    await noticeProcessor.ProcessAsync(notice.CompanyId, notice.Id, stoppingToken);
                }
                foreach (var decision in await db.NoticesOfDecision.AsNoTracking()
                    .Where(x => x.Status == NoticeOfDecisionStatus.PendingApproval)
                    .ToArrayAsync(stoppingToken))
                {
                    await decisionProcessor.ProcessAsync(decision.CompanyId, decision.Id, stoppingToken);
                }
            }
            catch when (!stoppingToken.IsCancellationRequested) { }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
