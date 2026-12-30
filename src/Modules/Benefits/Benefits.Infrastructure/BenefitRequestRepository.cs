using Benefits.Application;
using Benefits.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Benefits.Infrastructure;

internal sealed class BenefitRequestRepository(BenefitsDbContext db) : IBenefitRequestStore
{
    public Task<BenefitRequest[]> RequestsAsync(Guid company, Guid? employee, BenefitRequestStatus? status,
        CancellationToken ct) => db.Requests.AsNoTracking().Where(x => x.CompanyId == company &&
            (!employee.HasValue || x.EmployeeId == employee) && (!status.HasValue || x.Status == status))
        .OrderByDescending(x => x.CreatedAtUtc).ToArrayAsync(ct);

    public Task<BenefitRequest?> RequestAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.Requests : db.Requests.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<bool> DuplicateAsync(BenefitRequest row, CancellationToken ct) =>
        db.Requests.AnyAsync(x => x.CompanyId == row.CompanyId && x.EmployeeId == row.EmployeeId &&
            x.Id != row.Id && (x.Status == BenefitRequestStatus.Submitted ||
                x.Status == BenefitRequestStatus.UnderApproval || x.Status == BenefitRequestStatus.Approved) &&
            (row.ReceiptReference != null ? x.ReceiptReference == row.ReceiptReference :
                x.PlanId == row.PlanId && x.Kind == row.Kind && x.OccurrenceDate == row.OccurrenceDate &&
                x.DependentId == row.DependentId), ct);

    public Task<BenefitRequestEvent[]> EventsAsync(Guid company, Guid id, CancellationToken ct) =>
        db.RequestEvents.AsNoTracking().Where(x => x.CompanyId == company && x.RequestId == id)
            .OrderBy(x => x.OccurredAtUtc).ToArrayAsync(ct);

    public Task<bool> EventExistsAsync(Guid company, Guid eventId, string? action, CancellationToken ct) =>
        db.RequestEvents.AnyAsync(x => x.CompanyId == company && x.Id == eventId &&
            (action == null || x.Action == action), ct);

    public void Add(BenefitRequest request) => db.Requests.Add(request);
    public void Add(BenefitRequestEvent entry) => db.RequestEvents.Add(entry);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

internal sealed class BenefitApprovalRecovery(IServiceScopeFactory scopes, ILogger<BenefitApprovalRecovery> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var batch = scopes.CreateAsyncScope();
                var db = batch.ServiceProvider.GetRequiredService<BenefitsDbContext>();
                var pending = await db.Requests.AsNoTracking().Where(x => x.RequiresApproval &&
                    (x.Status == BenefitRequestStatus.Submitted ||
                        x.Status == BenefitRequestStatus.UnderApproval && x.CancellationTarget.HasValue))
                    .OrderBy(x => x.SubmittedAtUtc).ThenBy(x => x.Id).Take(50)
                    .Select(x => new { x.CompanyId, x.Id }).ToArrayAsync(stoppingToken);
                foreach (var row in pending)
                {
                    try
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        using var company = scope.ServiceProvider.GetRequiredService<IBenefitRecoveryCompany>().Enter(row.CompanyId);
                        await scope.ServiceProvider.GetRequiredService<BenefitApprovalProcessor>()
                            .ProcessAsync(row.CompanyId, row.Id, stoppingToken);
                    }
                    catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                    {
                        logger.LogWarning("Benefit request {RequestId} will retry after {ErrorType}.", row.Id, error.GetType().Name);
                    }
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Benefit approval recovery will retry after {ErrorType}.", error.GetType().Name);
            }
        }
    }
}
