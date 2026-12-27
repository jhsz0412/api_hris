using Leave.Application;
using Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveDraftAttachmentCleanup(IServiceScopeFactory scopes, ILogger<LeaveDraftAttachmentCleanup> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await RemoveAbandonedUploadsAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(error, "Leave draft attachment cleanup failed."); }
        }
    }

    private async Task RemoveAbandonedUploadsAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LeaveDbContext>();
        var transaction = scope.ServiceProvider.GetRequiredService<LeaveWriteTransaction>();
        var cutoff = DateTime.UtcNow.AddDays(-30);
        var candidates = await db.Applications.AsNoTracking().Where(app => app.Status == LeaveApplicationStatus.Draft &&
            (app.UpdatedAtUtc ?? app.CreatedAtUtc) < cutoff &&
            db.Attachments.Any(attachment => attachment.CompanyId == app.CompanyId && attachment.ApplicationId == app.Id))
            .OrderBy(app => app.UpdatedAtUtc ?? app.CreatedAtUtc).ThenBy(app => app.Id)
            .Select(app => new { app.CompanyId, app.Id }).Take(100).ToArrayAsync(ct);
        foreach (var candidate in candidates)
        {
            await transaction.RunAsync(candidate.CompanyId, LeaveWriteResources.Balances, async () =>
            {
                var draft = await db.Applications.SingleOrDefaultAsync(app => app.CompanyId == candidate.CompanyId &&
                    app.Id == candidate.Id && app.Status == LeaveApplicationStatus.Draft &&
                    (app.UpdatedAtUtc ?? app.CreatedAtUtc) < cutoff, ct);
                if (draft is null) return false;
                var files = await db.Attachments.Where(file => file.CompanyId == candidate.CompanyId && file.ApplicationId == candidate.Id)
                    .ToArrayAsync(ct);
                if (files.Length == 0) return false;
                db.Attachments.RemoveRange(files);
                draft.MarkChanged();
                return true;
            }, ct);
        }
    }
}
