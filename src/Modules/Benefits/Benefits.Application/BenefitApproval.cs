using Approvals.Application;
using Approvals.Domain;
using Benefits.Domain;

namespace Benefits.Application;

public interface IBenefitRecoveryCompany
{
    IDisposable Enter(Guid company);
}

public sealed class BenefitApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => ApprovalApplicationType.BenefitRequest;
}

public sealed class BenefitApprovalAttempt
{
    internal ApprovalSourceCycle? Cycle { get; set; }
}

public sealed class BenefitApprovalSource(IBenefitRequestStore requests, BenefitApprovalAttempt attempt)
    : IApprovalSubmissionSource
{
    public string ApplicationTypeCode => ApprovalApplicationType.BenefitRequest;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var cycle = attempt.Cycle;
        if (cycle is null || cycle.CompanyId != companyId || cycle.SourceRecordId != sourceRecordId) return null;
        var row = await requests.RequestAsync(companyId, sourceRecordId, false, ct);
        if (row is null || row.SubmissionKey != cycle.SubmissionKey || row.EmployeeId != cycle.ApplicantEmployeeId)
            return null;
        return new(companyId, sourceRecordId, row.EmployeeId, row.AwaitingApproval && !row.CancellationTarget.HasValue,
            row.SubmittedByUserId, null, row.AwaitingApproval && row.CancellationTarget.HasValue);
    }
}

public sealed class BenefitApprovalProcessor(IBenefitRequestStore requests, IBenefitEntitlementStore transactions,
    IApprovalConsumerService approvals, BenefitApprovalAttempt attempt, BenefitRequestResolution resolution)
{
    public Task ProcessAsync(Guid company, Guid id, CancellationToken ct) =>
        transactions.InTransactionAsync(company, async () =>
    {
        var request = await requests.RequestAsync(company, id, true, ct);
        if (request?.AwaitingApproval != true) return false;
        var cycle = new ApprovalSourceCycle(company, ApprovalApplicationType.BenefitRequest, id,
            request.EmployeeId, request.SubmissionKey!.Value, request.SubmissionKey);
        try
        {
            attempt.Cycle = cycle;
            var status = await approvals.GetStatusAsync(cycle, ct);
            if (request.CancellationTarget.HasValue)
            {
                if (status is null)
                {
                    await resolution.ResolveAsync(request, request.CancellationTarget.Value, null, request.DecisionReason,
                        null, request.SubmittedByUserId, ct);
                    return true;
                }
                if (status.Request.Status == ApprovalRequestStatus.Pending)
                    status = await approvals.CancelAsync(cycle, ct);
            }
            var receipt = status?.Request ?? (await approvals.SubmitAsync(
                new(company, cycle.ApplicationTypeCode, id, request.EmployeeId, cycle.SubmissionKey, cycle.CorrelationId), ct)).Request;
            request.AttachApproval(receipt.RequestId);
            await requests.SaveAsync(ct);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            await resolution.ResolveAsync(request, BenefitRequestStatus.Returned, null, error.Message,
                null, request.SubmittedByUserId, ct);
        }
        finally { attempt.Cycle = null; }

        return true;
    }, ct);
}

public sealed class BenefitApprovalOutcome(IBenefitRequestStore requests, IBenefitEntitlementStore transactions,
    BenefitRequestResolution resolution, IBenefitRecoveryCompany companyScope) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => ApprovalApplicationType.BenefitRequest;

    public async Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        using var scope = companyScope.Enter(outcome.CompanyId);
        await transactions.InTransactionAsync(outcome.CompanyId, async () =>
        {
            if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty ||
                outcome.RequestId == Guid.Empty)
                throw new ArgumentException("Invalid Benefits approval outcome.");
            if (await requests.EventExistsAsync(outcome.CompanyId, outcome.EventId, null, ct)) return false;
            var row = await requests.RequestAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct)
                ?? throw new KeyNotFoundException();
            if (row.EmployeeId != outcome.ApplicantEmployeeId || row.SubmissionKey != outcome.SubmissionKey ||
                row.ApprovalId.HasValue && row.ApprovalId != outcome.RequestId)
                throw new InvalidOperationException("The outcome does not identify this benefit approval cycle.");
            if (row.OutcomeId == outcome.EventId) return false;
            if (!row.AwaitingApproval) throw new InvalidOperationException("This benefit request is not awaiting approval.");
            row.AttachApproval(outcome.RequestId);
            var status = outcome.Outcome switch
            {
                ApprovalOutcome.Approved => BenefitRequestStatus.Approved,
                ApprovalOutcome.Rejected => BenefitRequestStatus.Rejected,
                ApprovalOutcome.Cancelled => row.CancellationTarget ?? BenefitRequestStatus.Cancelled,
                _ => throw new ArgumentException("Invalid Benefits approval decision.")
            };
            var reason = outcome.Outcome == ApprovalOutcome.Cancelled ? row.DecisionReason : null;
            await resolution.ResolveAsync(row, status, null, reason, outcome.EventId, null, ct);
            return true;
        }, ct);
    }
}
