using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Overtime.Application;
using Overtime.Domain;

namespace Overtime.Infrastructure;

internal sealed class OvertimeApprovalRecovery(IServiceScopeFactory scopes, ILogger<OvertimeApprovalRecovery> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var batch = scopes.CreateAsyncScope();
                var db = batch.ServiceProvider.GetRequiredService<OvertimeDbContext>();
                var pending = await db.Requests.AsNoTracking().Where(x => x.SubmissionKey.HasValue &&
                        (x.State == OvertimeRequestState.Submitted || x.State == OvertimeRequestState.UnderApproval && x.ReviewTarget.HasValue))
                    .OrderBy(x => x.UpdatedAtUtc).ThenBy(x => x.Id).Take(50)
                    .Select(x => new { x.CompanyId, x.Id }).ToArrayAsync(stoppingToken);
                foreach (var row in pending)
                {
                    try
                    {
                        await using var item = scopes.CreateAsyncScope();
                        using var company = item.ServiceProvider.GetRequiredService<IOvertimeRecoveryCompany>().Enter(row.CompanyId);
                        await item.ServiceProvider.GetRequiredService<OvertimeApprovalProcessor>().ProcessAsync(row.CompanyId, row.Id, stoppingToken);
                    }
                    catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning("Overtime approval {RequestId} will retry after {ErrorType}.", row.Id, error.GetType().Name);
                    }
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Overtime approval recovery will retry after {ErrorType}.", error.GetType().Name);
            }
        }
    }
}
