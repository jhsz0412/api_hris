using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PersonnelManagement.Application;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure;

internal sealed class ContractRecoveryWorker(IServiceScopeFactory scopes, ILogger<ContractRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scan = scopes.CreateAsyncScope();
                var due = await scan.ServiceProvider.GetRequiredService<IEmploymentContractRepository>().DueAsync(ct);
                foreach (var row in due)
                {
                    if (row.Status != EmploymentContractStatus.PendingApproval) continue;
                    try
                    {
                        await using var run = scopes.CreateAsyncScope();
                        using var company = run.ServiceProvider.GetRequiredService<IContractBackgroundCompany>().Enter(row.CompanyId);
                        await run.ServiceProvider.GetRequiredService<ContractSubmissionProcessor>()
                            .ProcessAsync(row.CompanyId, row.Id, ct);
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning("Contract {ContractId} recovery failed with {ErrorType}.", row.Id, error.GetType().Name);
                    }
                }
                foreach (var companyId in due.Where(x => x.Status is EmploymentContractStatus.Signed or EmploymentContractStatus.Active)
                             .Select(x => x.CompanyId).Distinct())
                {
                    try
                    {
                        await using var run = scopes.CreateAsyncScope();
                        await run.ServiceProvider.GetRequiredService<EmploymentContractService>()
                            .ProcessEffectiveDatesAsync(companyId, ct);
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning("Contract effectivity for company {CompanyId} failed with {ErrorType}.", companyId, error.GetType().Name);
                    }
                }

                await using var moveScan = scopes.CreateAsyncScope();
                var dueMovements = await moveScan.ServiceProvider.GetRequiredService<IEmployeeMovementRepository>().DueAsync(ct);
                foreach (var row in dueMovements.Where(x => x.Status == EmployeeMovementStatus.PendingApproval))
                {
                    try
                    {
                        await using var run = scopes.CreateAsyncScope();
                        using var company = run.ServiceProvider.GetRequiredService<IContractBackgroundCompany>().Enter(row.CompanyId);
                        await run.ServiceProvider.GetRequiredService<MovementSubmissionProcessor>()
                            .ProcessAsync(row.CompanyId, row.Id, ct);
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning("Movement {MovementId} recovery failed with {ErrorType}.", row.Id, error.GetType().Name);
                    }
                }
                foreach (var companyId in dueMovements.Where(x => x.Status is EmployeeMovementStatus.Approved or EmployeeMovementStatus.Scheduled)
                             .Select(x => x.CompanyId).Distinct())
                {
                    try
                    {
                        await using var run = scopes.CreateAsyncScope();
                        await run.ServiceProvider.GetRequiredService<EmployeeMovementService>()
                            .ExecuteDueMovementsAsync(companyId, ct);
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning("Movement execution for company {CompanyId} failed with {ErrorType}.", companyId, error.GetType().Name);
                    }
                }
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Contract recovery scan failed with {ErrorType}.", error.GetType().Name);
            }
        }
    }
}
