using System.Data;
using Approvals.Application;
using Approvals.Domain;
using Microsoft.EntityFrameworkCore;

namespace Approvals.Infrastructure.Persistence;

internal sealed class ApprovalExecutionRepository(ApprovalsDbContext db, ApprovalWriteTransaction transaction) : IApprovalExecutionRepository
{
    public Task<T> SubmitAsync<T>(Guid companyId, Guid applicationTypeId, Guid sourceRecordId, Guid submissionKey,
        Func<Task<T>> command, CancellationToken ct) =>
        // Wait for any workflow change before selecting a revision, then serialize retries and cycles.
        transaction.RunAsync(IsolationLevel.ReadCommitted,
            [(ApprovalWriteTransaction.WorkflowResource(companyId), "Shared"),
             ($"Approvals.SubmissionKey:{companyId:D}:{submissionKey:D}", "Exclusive"),
             ($"Approvals.Source:{companyId:D}:{applicationTypeId:D}:{sourceRecordId:D}", "Exclusive")], command, ct);

    public Task<T> ChangeRequestAsync<T>(Guid companyId, Guid requestId, Func<Task<T>> command, CancellationToken ct) =>
        transaction.RunAsync(IsolationLevel.ReadCommitted,
            [($"Approvals.Request:{companyId:D}:{requestId:D}", "Exclusive")], command, ct);

    public Task<ApprovalRequest?> FindSubmissionAsync(Guid companyId, Guid submissionKey, CancellationToken ct) =>
        db.Requests.AsNoTracking().SingleOrDefaultAsync(request =>
            request.CompanyId == companyId && request.SubmissionKey == submissionKey, ct);

    public Task<bool> HasPendingOrApprovedSourceAsync(Guid companyId, Guid applicationTypeId, Guid sourceRecordId, CancellationToken ct) =>
        db.Requests.AnyAsync(request => request.CompanyId == companyId && request.ApplicationTypeId == applicationTypeId &&
            request.SourceRecordId == sourceRecordId &&
            (request.Status == ApprovalRequestStatus.Pending || request.Status == ApprovalRequestStatus.Approved), ct);

    public Task<ApprovalRequest?> GetRequestAsync(Guid companyId, Guid requestId, bool track, CancellationToken ct)
    {
        var query = track ? db.Requests.AsTracking() : db.Requests.AsNoTracking();
        return query.Include(request => request.Levels).ThenInclude(level => level.Tasks).AsSingleQuery()
            .SingleOrDefaultAsync(request => request.CompanyId == companyId && request.Id == requestId, ct);
    }

    public void Add(ApprovalRequest request) => db.Requests.Add(request);
    public Task<ApprovalOutboxMessage?> GetOutcomeAsync(Guid companyId, Guid requestId, CancellationToken ct) =>
        db.OutboxMessages.AsNoTracking().SingleOrDefaultAsync(message => message.CompanyId == companyId && message.RequestId == requestId, ct);
    public void Add(ApprovalAuditEvent auditEvent) => db.AuditEvents.Add(auditEvent);
    public void Add(ApprovalOutboxMessage message) => db.OutboxMessages.Add(message);
}
