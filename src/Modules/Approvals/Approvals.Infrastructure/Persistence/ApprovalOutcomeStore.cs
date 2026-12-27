using Approvals.Application;
using Approvals.Domain;
using Microsoft.EntityFrameworkCore;

namespace Approvals.Infrastructure.Persistence;

internal sealed class ApprovalOutcomeStore(ApprovalsDbContext db) : IApprovalOutcomeStore
{
    public Task<Guid[]> DueAsync(string[] typeCodes, DateTime nowUtc, int limit, CancellationToken ct) =>
        (from message in Due(nowUtc)
         join request in db.Requests on new { message.CompanyId, Id = message.RequestId }
             equals new { request.CompanyId, request.Id }
         join type in db.ApplicationTypes on request.ApplicationTypeId equals type.Id
         where typeCodes.Contains(type.Code)
         orderby message.NextAttemptAtUtc, message.OccurredAtUtc, message.Id
         select message.Id).Take(limit).ToArrayAsync(ct);

    public async Task<ApprovalDeliveryLease?> TryLeaseAsync(Guid eventId, DateTime nowUtc, DateTime untilUtc, CancellationToken ct)
    {
        var token = Guid.NewGuid();
        var claimed = await Due(nowUtc).Where(message => message.Id == eventId)
            .ExecuteUpdateAsync(set => set.SetProperty(message => message.LeaseToken, token)
                .SetProperty(message => message.LeaseUntilUtc, untilUtc)
                .SetProperty(message => message.AttemptCount, message => message.AttemptCount + 1), ct);
        if (claimed == 0) return null;

        var row = await (from message in db.OutboxMessages
                         join request in db.Requests on new { message.CompanyId, Id = message.RequestId }
                             equals new { request.CompanyId, request.Id }
                         join type in db.ApplicationTypes on request.ApplicationTypeId equals type.Id
                         where message.Id == eventId && message.LeaseToken == token
                         select new
                         {
                             message.Id, message.CompanyId, type.Code, request.SourceRecordId, request.ApplicantEmployeeId,
                             message.RequestId, request.SubmissionKey, message.EventType, message.OccurredAtUtc, message.AttemptCount
                         }).SingleOrDefaultAsync(ct);
        if (row is null) return null;

        var outcome = row.EventType switch
        {
            ApprovalEventType.RequestApproved => ApprovalOutcome.Approved,
            ApprovalEventType.RequestRejected => ApprovalOutcome.Rejected,
            ApprovalEventType.RequestCancelled => ApprovalOutcome.Cancelled,
            _ => throw new InvalidOperationException("Unknown approval outcome.")
        };
        return new(new(row.Id, row.CompanyId, row.Code, row.SourceRecordId, row.ApplicantEmployeeId, row.RequestId,
            row.SubmissionKey, outcome, row.OccurredAtUtc), token, row.AttemptCount);
    }

    public async Task CompleteAsync(ApprovalDeliveryLease lease, DateTime nowUtc, CancellationToken ct)
    {
        var updated = await OwnedLease(lease).ExecuteUpdateAsync(set => set
            .SetProperty(message => message.ProcessedAtUtc, nowUtc)
            .SetProperty(message => message.NextAttemptAtUtc, (DateTime?)null)
            .SetProperty(message => message.LeaseUntilUtc, (DateTime?)null)
            .SetProperty(message => message.LeaseToken, (Guid?)null), ct);
        if (updated == 0) throw new InvalidOperationException("The approval outcome lease is no longer current.");
    }

    public Task RetryAsync(ApprovalDeliveryLease lease, DateTime nextAttemptUtc, CancellationToken ct) =>
        OwnedLease(lease).ExecuteUpdateAsync(set => set
            .SetProperty(message => message.NextAttemptAtUtc, nextAttemptUtc)
            .SetProperty(message => message.LeaseUntilUtc, (DateTime?)null)
            .SetProperty(message => message.LeaseToken, (Guid?)null), ct);

    private IQueryable<ApprovalOutboxMessage> Due(DateTime nowUtc) =>
        db.OutboxMessages.Where(message => message.ProcessedAtUtc == null &&
            (message.NextAttemptAtUtc == null || message.NextAttemptAtUtc <= nowUtc) &&
            (message.LeaseUntilUtc == null || message.LeaseUntilUtc <= nowUtc));

    private IQueryable<ApprovalOutboxMessage> OwnedLease(ApprovalDeliveryLease lease) =>
        db.OutboxMessages.Where(message => message.Id == lease.Outcome.EventId && message.CompanyId == lease.Outcome.CompanyId &&
            message.LeaseToken == lease.Token && message.ProcessedAtUtc == null);
}
