using Approvals.Application;
using Approvals.Domain;
using Recruitment.Domain;

namespace Recruitment.Application;

public interface IManpowerRecoveryCompany
{
    IDisposable Enter(Guid companyId);
}

public sealed class ManpowerApprovalAttempt
{
    internal ApprovalSourceCycle? Cycle { get; set; }
}

public sealed class ManpowerApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => ManpowerApprovalSource.Code;
}

public sealed class ManpowerApprovalSource(IManpowerRepository repository, IRecruitmentAccess access, ManpowerApprovalAttempt attempt)
    : IApprovalSubmissionSource
{
    public const string Code = "MANPOWER_REQUEST";
    public string ApplicationTypeCode => Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var item = await repository.FindAsync(companyId, sourceRecordId, false, ct);
        if (item?.SubmissionKey is not Guid key) return null;
        if (attempt.Cycle is { } saved && saved.CompanyId == companyId && saved.SourceRecordId == sourceRecordId && saved.SubmissionKey == key)
        {
            var userId = item.ClosureActor ?? (await repository.HistoryAsync(companyId, sourceRecordId, ct))
                .FirstOrDefault(x => x.SubmissionKey == key && x.Action == "Submitted")?.UserId;
            return new(companyId, sourceRecordId, item.RequesterEmployeeId, item.Status == ManpowerStatus.Submitted,
                userId, null, item.PendingClosure.HasValue && item.Pending);
        }

        var actor = ReadActor(item);
        return actor is null ? null : new(companyId, sourceRecordId, item.RequesterEmployeeId, false, actor.UserId, actor.EmployeeId);
    }

    internal static ApprovalSourceCycle Cycle(ManpowerRequest item) =>
        new(item.CompanyId, Code, item.Id, item.RequesterEmployeeId,
            item.SubmissionKey ?? throw new InvalidOperationException("No manpower approval cycle exists."), item.SubmissionKey);

    private RecruitmentActor? ReadActor(ManpowerRequest item)
    {
        try
        {
            var actor = access.RequireCompany(RecruitmentPermissions.ManpowerRead, false);
            if (actor.CompanyId == item.CompanyId) return actor;
        }
        catch (UnauthorizedAccessException) { }
        try
        {
            var actor = access.RequireCompany(RecruitmentPermissions.ManpowerOwn, false);
            return actor.CompanyId == item.CompanyId && actor.EmployeeId == item.RequesterEmployeeId ? actor : null;
        }
        catch (UnauthorizedAccessException) { return null; }
    }
}

public sealed class ManpowerApprovalProcessor(IManpowerRepository repository, IApprovalConsumerService approvals,
    ManpowerApprovalAttempt attempt, TimeProvider clock)
{
    public async Task ProcessAsync(Guid companyId, Guid requestId, CancellationToken ct)
    {
        var item = await repository.FindAsync(companyId, requestId, false, ct);
        if (item is null || !item.Pending || item.NextAttemptUtc is null) return;
        var cycle = ManpowerApprovalSource.Cycle(item);
        attempt.Cycle = cycle;
        try
        {
            var status = await approvals.GetStatusAsync(cycle, ct);
            var receipt = status?.Request;
            if (receipt is null)
                receipt = (await approvals.SubmitAsync(new(cycle.CompanyId, cycle.ApplicationTypeCode, cycle.SourceRecordId,
                    cycle.ApplicantEmployeeId, cycle.SubmissionKey, cycle.CorrelationId), ct)).Request;

            var closure = await repository.WriteAsync(async () =>
            {
                var active = await FindCycleAsync(cycle, ct);
                if (active is null) return false;
                var starting = active.Status == ManpowerStatus.Submitted;
                active.AttachApproval(receipt.RequestId, receipt.WorkflowVersion);
                if (starting) Record(active, "Approval started", null);
                return active.PendingClosure.HasValue;
            }, ct);
            if (!closure) return;

            if (receipt.Status == ApprovalRequestStatus.Pending)
            {
                try { await approvals.CancelAsync(cycle, ct); }
                catch (InvalidOperationException)
                {
                    var current = await approvals.GetStatusAsync(cycle, ct);
                    if (current is null || current.Request.Status == ApprovalRequestStatus.Pending) throw;
                }
            }
            // The outcome worker applies the result. Back off continued checks until it commits.
            await RetryAsync(cycle, ct);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            await repository.WriteAsync(async () =>
            {
                var active = await FindCycleAsync(cycle, ct);
                if (active is null || active.ApprovalRequestId.HasValue) return false;
                var actor = active.ClosureActor;
                var note = active.ClosureReason ?? error.Message[..Math.Min(500, error.Message.Length)];
                active.Finish(active.PendingClosure ?? ManpowerStatus.Returned, null);
                Record(active, "Approval could not start", actor, note);
                return true;
            }, ct);
        }
        catch when (!ct.IsCancellationRequested)
        {
            await RetryAsync(cycle, ct);
            throw;
        }
        finally { attempt.Cycle = null; }
    }

    private Task<bool> RetryAsync(ApprovalSourceCycle cycle, CancellationToken ct) => repository.WriteAsync(async () =>
    {
        var active = await FindCycleAsync(cycle, ct);
        if (active?.NextAttemptUtc is null) return false;
        active.ScheduleRetry(clock.GetUtcNow().UtcDateTime);
        return true;
    }, ct);

    private async Task<ManpowerRequest?> FindCycleAsync(ApprovalSourceCycle cycle, CancellationToken ct)
    {
        var item = await repository.FindAsync(cycle.CompanyId, cycle.SourceRecordId, true, ct);
        return item is { Pending: true } && item.SubmissionKey == cycle.SubmissionKey ? item : null;
    }

    private void Record(ManpowerRequest item, string action, Guid? actor, string? note = null) => repository.Add(new ManpowerHistory(
        item.CompanyId, item.Id, item.Status, action, clock.GetUtcNow().UtcDateTime, actor, item.SubmissionKey, item.ApprovalRequestId, note));
}

public sealed class ManpowerApprovalOutcomeHandler(IManpowerRepository repository, TimeProvider clock) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => ManpowerApprovalSource.Code;

    public Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid manpower approval outcome.");
        return repository.WriteAsync(async () =>
        {
            if (await repository.HasReceiptAsync(outcome.CompanyId, outcome.EventId, ct)) return false;
            var item = await repository.FindAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            if (item is null || item.RequesterEmployeeId != outcome.ApplicantEmployeeId || item.SubmissionKey != outcome.SubmissionKey)
                throw new InvalidOperationException("The approval outcome does not match the manpower request.");
            var result = outcome.Outcome switch
            {
                ApprovalOutcome.Approved => ManpowerStatus.Approved,
                ApprovalOutcome.Rejected => ManpowerStatus.Rejected,
                ApprovalOutcome.Cancelled => item.PendingClosure ?? ManpowerStatus.Cancelled,
                _ => throw new ArgumentException("Unknown manpower approval outcome.")
            };
            var note = outcome.Outcome == ApprovalOutcome.Cancelled ? item.ClosureReason : null;
            var actor = outcome.Outcome == ApprovalOutcome.Cancelled ? item.ClosureActor : null;
            item.Finish(result, outcome.RequestId);
            repository.Add(new ManpowerHistory(item.CompanyId, item.Id, item.Status, "Approval outcome applied",
                outcome.OccurredAtUtc, actor, item.SubmissionKey, outcome.RequestId, note));
            repository.Add(new ManpowerOutcomeReceipt(item.CompanyId, outcome.EventId, item.Id, clock.GetUtcNow().UtcDateTime));
            return true;
        }, ct);
    }
}
