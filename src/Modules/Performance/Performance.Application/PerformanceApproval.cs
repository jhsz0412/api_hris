using Approvals.Application;
using Approvals.Domain;
using Performance.Domain;

namespace Performance.Application;

public interface IPerformanceRecoveryCompany
{
    IDisposable Enter(Guid company);
}

public sealed class PerformanceApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => ApprovalApplicationType.PerformanceEvaluation;
}

public sealed class PerformanceApprovalAttempt
{
    internal ApprovalSourceCycle? Cycle { get; set; }
}

public sealed class PerformanceApprovalSource(IFinalEvaluations results, PerformanceApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public string ApplicationTypeCode => ApprovalApplicationType.PerformanceEvaluation;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        if (attempt.Cycle is not { } cycle || cycle.CompanyId != companyId || cycle.SourceRecordId != sourceRecordId)
            return null;
        var result = await results.FindAsync(companyId, sourceRecordId, false, ct);
        if (result is null || result.SubmissionKey != cycle.SubmissionKey || result.EmployeeId != cycle.ApplicantEmployeeId) return null;
        return new(companyId, sourceRecordId, result.EmployeeId, result.Pending,
            result.ReturnRequestedByUserId ?? result.ReviewedByUserId, null, result.Pending && result.ReturnRequestedByUserId.HasValue);
    }

    internal static ApprovalSourceCycle Cycle(FinalEvaluationResult result) => new(result.CompanyId,
        ApprovalApplicationType.PerformanceEvaluation, result.Id, result.EmployeeId, result.SubmissionKey!.Value, result.SubmissionKey);
}

public sealed class PerformanceApprovalProcessor(IFinalEvaluations results, IPerformanceEvaluations evaluations,
    IApprovalConsumerService approvals, PerformanceApprovalAttempt attempt, TimeProvider clock)
{
    public async Task ProcessAsync(Guid company, Guid id, CancellationToken ct)
    {
        var result = await results.FindAsync(company, id, true, ct);
        if (result?.Pending != true) return;
        var evaluation = await evaluations.EvaluationAsync(company, result.EvaluationId, ct) ?? throw new KeyNotFoundException();
        var cycle = PerformanceApprovalSource.Cycle(result);
        attempt.Cycle = cycle;
        try
        {
            var status = await approvals.GetStatusAsync(cycle, ct);
            var receipt = status?.Request ?? (await approvals.SubmitAsync(
                new(company, cycle.ApplicationTypeCode, id, cycle.ApplicantEmployeeId, cycle.SubmissionKey, cycle.CorrelationId), ct)).Request;
            if (result.ReturnRequestedByUserId.HasValue && receipt.Status == ApprovalRequestStatus.Pending)
            {
                try { await approvals.CancelAsync(cycle, ct); }
                catch (InvalidOperationException)
                {
                    if ((await approvals.GetStatusAsync(cycle, ct))?.Request.Status == ApprovalRequestStatus.Pending) throw;
                }
            }
            result.ApprovalReceived(receipt.RequestId);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            Finish(error.Message);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            result.Retry(clock.GetUtcNow());
        }
        finally { attempt.Cycle = null; }
        await evaluations.SaveAsync(ct);

        void Finish(string? message)
        {
            result.FinishApproval(evaluation, null, null, false, message);
            evaluations.Add(new PerformanceLifecycleEvent(company, result.PeriodId, result.EvaluationId, "Final approval returned",
                result.ReturnRequestedByUserId ?? result.ReviewedByUserId, clock.GetUtcNow(), message));
        }
    }
}

public sealed class PerformanceApprovalOutcome(IFinalEvaluations results, IPerformanceEvaluations evaluations) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => ApprovalApplicationType.PerformanceEvaluation;

    public async Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid Performance approval outcome.");
        var result = await results.FindAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct) ?? throw new KeyNotFoundException();
        if (result.SubmissionKey != outcome.SubmissionKey || result.EmployeeId != outcome.ApplicantEmployeeId ||
            result.ApprovalId.HasValue && result.ApprovalId != outcome.RequestId)
            throw new InvalidOperationException("The outcome does not identify this evaluation approval cycle.");
        if (result.OutcomeId == outcome.EventId) return;
        var evaluation = await evaluations.EvaluationAsync(outcome.CompanyId, result.EvaluationId, ct) ?? throw new KeyNotFoundException();
        var approved = outcome.Outcome == ApprovalOutcome.Approved;
        var message = outcome.Outcome switch
        {
            ApprovalOutcome.Approved => result.ReturnReason,
            ApprovalOutcome.Rejected => "Centralized Approvals rejected this version.",
            ApprovalOutcome.Cancelled => result.ReturnReason ?? "Centralized Approvals cancelled this version.",
            _ => throw new ArgumentException("Unsupported evaluation approval outcome.")
        };
        result.FinishApproval(evaluation, outcome.RequestId, outcome.EventId, approved, message);
        evaluations.Add(new PerformanceLifecycleEvent(outcome.CompanyId, result.PeriodId, result.EvaluationId,
            result.Status == PerformanceResultStatus.Finalized ? "Evaluation finalized after approval" : "Final approval returned",
            result.ReviewedByUserId, new DateTimeOffset(outcome.OccurredAtUtc, TimeSpan.Zero), message));
        await evaluations.SaveAsync(ct);
    }
}
