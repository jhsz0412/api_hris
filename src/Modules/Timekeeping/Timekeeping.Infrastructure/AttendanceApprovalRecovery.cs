using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Timekeeping.Application;

namespace Timekeeping.Infrastructure;

internal sealed class AttendanceApprovalRecovery(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AttendanceApprovalRecovery> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scan = scopes.CreateAsyncScope();
                var store = scan.ServiceProvider.GetRequiredService<IAttendanceApplicationStore>();
                foreach (var row in await store.DueAsync(clock.GetUtcNow().UtcDateTime, ct))
                {
                    await using var run = scopes.CreateAsyncScope();
                    try
                    {
                        using var company = run.ServiceProvider.GetRequiredService<IAttendanceBackgroundCompany>().Enter(row.Company);
                        await run.ServiceProvider.GetRequiredService<AttendanceApprovalProcessor>().ProcessAsync(row.Company, row.Application, ct);
                    }
                    catch (Exception error) when (!ct.IsCancellationRequested)
                    {
                        logger.LogWarning("Attendance application {ApplicationId} routing retry failed with {ErrorType}.", row.Application, error.GetType().Name);
                    }
                }
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Attendance application recovery scan failed with {ErrorType}.", error.GetType().Name);
            }
        }
    }
}
