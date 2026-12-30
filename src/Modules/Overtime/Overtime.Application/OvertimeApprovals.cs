using System.Text.Json;
using Approvals.Application;
using Approvals.Domain;
using Overtime.Domain;

namespace Overtime.Application;

public interface IOvertimeRecoveryCompany
{
    IDisposable Enter(Guid company);
}

public sealed class OvertimeApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => ApprovalApplicationType.Overtime;
}

public sealed class OvertimeApprovalAttempt
{
    internal ApprovalSourceCycle? Cycle { get; set; }
}

public sealed class OvertimeApprovalSource(IOvertimeStore store, OvertimeApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public string ApplicationTypeCode => ApprovalApplicationType.Overtime;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var cycle = attempt.Cycle;
        if (cycle is null || cycle.CompanyId != companyId || cycle.SourceRecordId != sourceRecordId) return null;
        var row = await store.RequestAsync(companyId, sourceRecordId, false, ct);
        if (row is null || row.SubmissionKey != cycle.SubmissionKey || row.EmployeeId != cycle.ApplicantEmployeeId) return null;
        return new(companyId, sourceRecordId, row.EmployeeId, row.State == OvertimeRequestState.Submitted && !row.ReviewTarget.HasValue,
            row.ReviewActorId ?? row.SubmittedByUserId, CanCancel: row.ReviewTarget.HasValue, RequireIndependentApproval: true);
    }
}

public sealed class OvertimeApprovalProcessor(IOvertimeStore store, IApprovalConsumerService approvals, OvertimeApprovalAttempt attempt,
    TimeProvider clock)
{
    public Task ProcessAsync(Guid company, Guid id, CancellationToken ct) => store.WriteAsync(company, async () =>
    {
        var row = await store.RequestAsync(company, id, true, ct);
        if (row is null || row.SubmissionKey is not Guid key || row.State is not (OvertimeRequestState.Submitted or OvertimeRequestState.UnderApproval) ||
            row.State == OvertimeRequestState.UnderApproval && !row.ReviewTarget.HasValue)
            return false;

        var cycle = new ApprovalSourceCycle(company, ApprovalApplicationType.Overtime, id, row.EmployeeId, key, key);
        try
        {
            attempt.Cycle = cycle;
            if (row.Plan().PolicyRules?.RequiresApproval == false)
            {
                Resolve(row.ReviewTarget ?? OvertimeRequestState.Approved, null);
                return true;
            }
            var status = await approvals.GetStatusAsync(cycle, ct);
            if (row.ReviewTarget is OvertimeRequestState target)
            {
                if (status is null) Resolve(target, null);
                else if (status.Request.Status == ApprovalRequestStatus.Pending) await approvals.CancelAsync(cycle, ct);
                return true;
            }

            var receipt = status?.Request ?? (await approvals.SubmitAsync(
                new(company, cycle.ApplicationTypeCode, id, row.EmployeeId, key, key), ct)).Request;
            row.AttachApproval(receipt.RequestId);
            AddEvent(store, clock, row, Guid.NewGuid(), "ApprovalRouted", row.SubmittedByUserId);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            Resolve(OvertimeRequestState.Returned, null, error.Message);
        }
        finally { attempt.Cycle = null; }
        return true;

        void Resolve(OvertimeRequestState state, Guid? approval, string? reason = null)
        {
            row.ApplyApproval(state, approval, reason);
            AddEvent(store, clock, row, Guid.NewGuid(), state == OvertimeRequestState.Approved ? "AuthorizedByPolicy" : state.ToString(),
                row.ReviewActorId ?? row.SubmittedByUserId);
        }
    }, ct);

    internal static void AddEvent(IOvertimeStore store, TimeProvider clock, OvertimeRequest row, Guid operation,
        string action, Guid? actor) => store.Add(new OvertimeRequestEvent
    {
        CompanyId = row.CompanyId, RequestId = row.Id, OperationId = operation, ActorUserId = actor ?? Guid.Empty,
        Action = action, State = row.State, Version = row.Version, OccurredAt = clock.GetUtcNow(), ApprovalRequestId = row.ApprovalRequestId,
        ReviewSnapshotJson = JsonSerializer.Serialize(new { row.ReviewReason, Authorization = row.Authorization() })
    });
}

public sealed class OvertimeApprovalOutcomeHandler(IOvertimeStore store, IOvertimeRecoveryCompany scope, TimeProvider clock)
    : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => ApprovalApplicationType.Overtime;

    public async Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid overtime approval outcome.");
        using var company = scope.Enter(outcome.CompanyId);
        await store.WriteAsync(outcome.CompanyId, async () =>
        {
            if ((await store.EventsAsync(outcome.CompanyId, outcome.SourceRecordId, ct)).Any(x => x.OperationId == outcome.EventId))
                return false;
            var row = await store.RequestAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct)
                ?? throw new KeyNotFoundException("Overtime request not found.");
            if (row.EmployeeId != outcome.ApplicantEmployeeId || row.SubmissionKey != outcome.SubmissionKey)
                throw new InvalidOperationException("The outcome does not match this overtime approval cycle.");
            var result = outcome.Outcome switch
            {
                ApprovalOutcome.Approved => OvertimeRequestState.Approved,
                ApprovalOutcome.Rejected => OvertimeRequestState.Rejected,
                ApprovalOutcome.Cancelled => row.ReviewTarget ?? OvertimeRequestState.Cancelled,
                _ => throw new ArgumentException("Unsupported overtime approval outcome.")
            };
            row.ApplyApproval(result, outcome.RequestId);
            OvertimeApprovalProcessor.AddEvent(store, clock, row, outcome.EventId, result.ToString(), null);
            return true;
        }, ct);
    }
}
