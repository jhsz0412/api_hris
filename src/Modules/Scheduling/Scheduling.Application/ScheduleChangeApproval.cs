using Approvals.Application;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed class ScheduleChangeAttempt
{
    internal Guid? Company { get; set; }
    internal Guid? Application { get; set; }
    internal Guid? Key { get; set; }
    internal Guid? Lease { get; set; }
    internal bool Cancelling { get; set; }
}

public sealed class ScheduleChangeApproval(ISchedulingStore store, ISchedulingAccess access, ScheduleChangeAttempt attempt)
    : IApprovalSubmissionSource
{
    public const string Code = "CHANGE_SCHEDULE";
    public string ApplicationTypeCode => Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var row = await store.ChangeAsync(companyId, sourceRecordId, false, ct);
        if (row?.SubmissionKey is not Guid key) return null;
        if (attempt.Lease is Guid token)
        {
            if (attempt.Company != companyId || attempt.Application != sourceRecordId || attempt.Key != key ||
                row.LeaseToken != token || row.ApprovalStatus != ScheduleApprovalStatus.SubmissionPending)
                return null;
            return new(companyId, row.Id, row.EmployeeId, true, row.SubmittedByUserId, row.SubmittedByEmployeeId);
        }
        var actor = access.Require(attempt.Cancelling ? SchedulingPermissions.ChangesCancel : SchedulingPermissions.ChangesRead, attempt.Cancelling);
        if (actor.CompanyId != companyId || (attempt.Cancelling ? row.EmployeeId != actor.EmployeeId : !ScheduleChangeService.Visible(row, actor)))
            return null;
        return new(companyId, row.Id, row.EmployeeId, false, actor.UserId, actor.EmployeeId, attempt.Cancelling);
    }
}

public sealed class ScheduleChangeConsumerRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => ScheduleChangeApproval.Code;
}

public sealed class ScheduleChangeProcessor(ISchedulingStore store, IApprovalConsumerService approvals,
    ScheduleChangeAttempt attempt, TimeProvider clock)
{
    public async Task ProcessAsync(Guid company, Guid id, CancellationToken ct)
    {
        var claimed = await store.WriteAsync(company, async () =>
        {
            var row = await store.ChangeAsync(company, id, true, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            if (row?.SubmissionKey is null || row.ApprovalStatus != ScheduleApprovalStatus.SubmissionPending ||
                !row.NextAttemptAtUtc.HasValue || row.NextAttemptAtUtc > now) return null;
            row.Lease(now);
            return row;
        }, ct);
        if (claimed?.SubmissionKey is not Guid key) return;
        attempt.Company = company;
        attempt.Application = id;
        attempt.Key = key;
        attempt.Lease = claimed.LeaseToken;
        ApprovalSubmissionResult? receipt = null;
        string? failure = null;
        try { receipt = await approvals.SubmitAsync(new(company, ScheduleChangeApproval.Code, id, claimed.EmployeeId, key, key), ct); }
        catch (ApprovalSubmissionRejectedException error) { failure = error.Message[..Math.Min(500, error.Message.Length)]; }
        catch (Exception) when (!ct.IsCancellationRequested) { /* The receipt may already exist. Retry the same key. */ }
        finally { attempt.Lease = null; }
        await store.WriteAsync(company, async () =>
        {
            var row = await store.ChangeAsync(company, id, true, ct);
            if (row?.SubmissionKey != key || row!.LeaseToken != claimed.LeaseToken ||
                row.ApprovalStatus != ScheduleApprovalStatus.SubmissionPending) return false;
            var now = clock.GetUtcNow().UtcDateTime;
            if (receipt is not null)
            {
                row.RecordRequest(receipt.Request.RequestId);
                store.Add(new ScheduleChangeEvent(company, id, "Approval requested", now, null, null));
            }
            else if (failure is not null)
            {
                row.RoutingFailed(failure);
                store.Add(new ScheduleChangeEvent(company, id, "Routing failed", now, null, failure));
            }
            else row.Retry(now);
            return true;
        }, ct);
    }
}

public sealed class ScheduleChangeOutcomeHandler(ISchedulingStore store, ScheduleChangePlanner planner,
    IScheduleChangeBackgroundCompany scope) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => ScheduleChangeApproval.Code;

    public async Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid Change Schedule outcome.");
        using var selected = scope.Enter(outcome.CompanyId);
        await store.WriteAsync(outcome.CompanyId, async () =>
        {
            var row = await store.ChangeAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            if (row is null || row.EmployeeId != outcome.ApplicantEmployeeId)
                throw new InvalidOperationException("The outcome does not match a company schedule application.");
            var existing = await store.ReceiptAsync(outcome.CompanyId, outcome.EventId, ct);
            if (existing is not null)
            {
                if (existing.ApplicationId != row.Id || existing.SubmissionKey != outcome.SubmissionKey || existing.RequestId != outcome.RequestId)
                    throw new InvalidOperationException("The event ID belongs to another schedule application.");
                return false;
            }
            if (row.SubmissionKey != outcome.SubmissionKey) return false;
            if (row.ApprovalStatus is not (ScheduleApprovalStatus.SubmissionPending or ScheduleApprovalStatus.Pending))
                throw new InvalidOperationException("A different approval event already completed this schedule change.");
            row.RecordRequest(outcome.RequestId);
            var approval = outcome.Outcome switch
            {
                ApprovalOutcome.Approved => ScheduleApprovalStatus.Approved,
                ApprovalOutcome.Rejected => ScheduleApprovalStatus.Rejected,
                ApprovalOutcome.Cancelled => ScheduleApprovalStatus.Cancelled,
                _ => throw new ArgumentException("Unknown approval outcome.")
            };
            Guid? revision = null;
            string? conflict = null;
            if (approval == ScheduleApprovalStatus.Approved)
            {
                try { revision = await planner.ApplyAsync(row, ct); }
                catch (ScheduleChangeConflictException error) { conflict = error.Message[..Math.Min(error.Message.Length, 500)]; }
            }
            row.Complete(approval, revision, conflict);
            store.Add(new ScheduleChangeReceipt(row.CompanyId, outcome.EventId, row.Id, outcome.SubmissionKey, outcome.RequestId));
            store.Add(new ScheduleChangeEvent(row.CompanyId, row.Id, approval.ToString(), outcome.OccurredAtUtc, null, conflict));
            return true;
        }, ct);
    }
}
