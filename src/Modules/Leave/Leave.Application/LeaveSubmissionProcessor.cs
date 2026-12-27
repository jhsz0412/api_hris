using Approvals.Application;
using Leave.Domain;
using Microsoft.Extensions.Logging;

namespace Leave.Application;

public sealed class LeaveSubmissionProcessor(ILeaveApplicationRepository applications, ILeaveSubmissionStore submissions,
    IApprovalConsumerService approvals, LeaveApprovalAttempt attempt, LeaveSubmissionSettlement settlement,
    TimeProvider clock, ILogger<LeaveSubmissionProcessor> logger)
{
    public async Task ProcessAsync(Guid companyId, Guid key, CancellationToken ct)
    {
        var claimed = await applications.WriteAsync(companyId, async () =>
        {
            var intent = await submissions.FindAsync(companyId, key, track: true, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            if (intent is null || !intent.CanLease(now)) return null;
            intent.Lease(now);
            return intent;
        }, ct);
        if (claimed is null) return;

        attempt.CompanyId = companyId;
        attempt.ApplicationId = claimed.ApplicationId;
        attempt.SubmissionKey = key;
        attempt.LeaseToken = claimed.LeaseToken;
        ApprovalSubmissionResult? result = null;
        string? error = null;
        try
        {
            result = await approvals.SubmitAsync(new(companyId, LeaveApproval.Code, claimed.ApplicationId,
                claimed.EmployeeId, key, key), ct);
        }
        catch (ApprovalSubmissionRejectedException rejected)
        {
            // This exception only represents routing validation after Approvals checked the cycle under its submit lock.
            error = rejected.Message.Length <= 500 ? rejected.Message : rejected.Message[..500];
        }
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Leave submission {SubmissionKey} will retry after {ErrorType}.", key, failure.GetType().Name);
        }
        finally
        {
            attempt.LeaseToken = null;
        }

        await applications.WriteAsync(companyId, async () =>
        {
            var intent = await submissions.FindAsync(companyId, key, track: true, ct);
            if (intent is null || intent.LeaseToken != claimed.LeaseToken || intent.FinishedAtUtc is not null) return false;
            var draft = await applications.FindAsync(companyId, intent.ApplicationId, track: true, ct);
            if (draft?.SubmissionKey != key) return false;

            if (result is not null)
            {
                intent.RecordRequest(result.Request.RequestId);
                draft.ConfirmSubmission();
                applications.Record(draft, LeaveApplicationEventKind.Submitted, clock.GetUtcNow().UtcDateTime);
            }
            else if (error is not null)
            {
                await settlement.SettleAsync(intent, approved: false, ct);
                intent.Finish(clock.GetUtcNow().UtcDateTime, error);
                draft.FailSubmission(error);
                applications.Record(draft, LeaveApplicationEventKind.RoutingFailed, clock.GetUtcNow().UtcDateTime, reason: error);
            }
            else intent.Retry(clock.GetUtcNow().UtcDateTime);
            return true;
        }, ct);
    }
}

public sealed class LeaveSubmissionSettlement(ILeaveBalanceRepository balances)
{
    public async Task SettleAsync(LeaveSubmissionIntent intent, bool approved, CancellationToken ct)
    {
        if (intent.ReservedDays == 0m) return;
        var account = await balances.GetAccountAsync(intent.CompanyId, intent.EmployeeId, intent.LeaveTypeId,
            intent.LeavePeriodId, track: true, ct) ?? throw new InvalidOperationException("Leave reservation account is unavailable.");
        balances.AddEntry(account.Settle(intent.ApplicationId, intent.Key, intent.ReservedDays, approved));
    }
}
