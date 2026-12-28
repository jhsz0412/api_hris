using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Recruitment.Infrastructure.Persistence;

namespace Recruitment.Infrastructure;

internal sealed class CareerVerificationCleanup(IServiceScopeFactory scopes, TimeProvider clock, ILogger<CareerVerificationCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
                var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-1);
                await db.CareerVerifications.Where(x => x.ExpiresAtUtc < cutoff).ExecuteDeleteAsync(ct);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Careers verification cleanup failed with {ErrorType}.", error.GetType().Name);
            }
        }
    }
}
