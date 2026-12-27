using Approvals.Application;
using Microsoft.Extensions.Logging;

namespace Approvals.Infrastructure;

public sealed class ApprovalOutcomeDispatcher(IApprovalOutcomeStore store, IEnumerable<IApprovalOutcomeHandler> handlers,
    TimeProvider clock, ILogger<ApprovalOutcomeDispatcher> logger)
{
    public async Task<int> DispatchAsync(CancellationToken ct)
    {
        var byType = handlers.ToLookup(handler => handler.ApplicationTypeCode, StringComparer.Ordinal);
        var types = byType.Where(group => group.Count() == 1).Select(group => group.Key).ToArray();
        if (types.Length == 0) return 0;
        var count = 0;
        foreach (var eventId in await store.DueAsync(types, clock.GetUtcNow().UtcDateTime, 50, ct))
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var lease = await store.TryLeaseAsync(eventId, now, now.AddMinutes(2), ct);
            if (lease is null) continue;
            try
            {
                await byType[lease.Outcome.ApplicationTypeCode].Single().ApplyAsync(lease.Outcome, ct);
                await store.CompleteAsync(lease, clock.GetUtcNow().UtcDateTime, ct);
                count++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                // A handler may have committed before a lost acknowledgment. The next lease uses the same event ID.
                logger.LogWarning("Approval outcome {EventId} was not acknowledged on attempt {Attempt}. Error type {ErrorType}.",
                    eventId, lease.AttemptCount, error.GetType().Name);
                var retry = TimeSpan.FromSeconds(Math.Min(900, 5 * (1 << Math.Min(8, lease.AttemptCount - 1))));
                await store.RetryAsync(lease, clock.GetUtcNow().UtcDateTime.Add(retry), ct);
            }
        }
        return count;
    }
}
