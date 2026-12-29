using Approvals.Application;
using Approvals.Domain;
using Offboarding.Domain;

namespace Offboarding.Application;

public interface IOffboardingRecoveryCompany
{
    IDisposable Enter(Guid company);
}

public sealed class SeparationRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => SeparationApprovalSource.Code;
}

public sealed class SeparationApprovalAttempt
{
    internal ApprovalSourceCycle? Cycle { get; set; }
}

public sealed class SeparationApprovalSource(ISeparationRepository repository, IOffboardingAccess access,
    SeparationApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public const string Code = "EMPLOYMENT_SEPARATION";
    public string ApplicationTypeCode => Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var item = await repository.FindAsync(companyId, sourceRecordId, false, ct);
        if (item?.SubmissionKey is not Guid key) return null;
        if (attempt.Cycle is { } cycle && cycle.CompanyId == companyId && cycle.SourceRecordId == sourceRecordId && cycle.SubmissionKey == key)
            return new(companyId, sourceRecordId, item.EmployeeId, item.Status == SeparationState.Submitted,
                item.ClosureActor ?? item.SubmissionActor, null, item.Pending && item.ClosureIntent.HasValue);
        if (access.Has(OffboardingPermissions.RequestsRead, false) &&
            access.Require(OffboardingPermissions.RequestsRead, false).CompanyId == companyId)
            return new(companyId, sourceRecordId, item.EmployeeId, false);
        if (access.Has(OffboardingPermissions.Own, false))
        {
            var actor = access.Require(OffboardingPermissions.Own, false);
            if (actor.CompanyId == companyId && actor.EmployeeId == item.EmployeeId)
                return new(companyId, sourceRecordId, item.EmployeeId, false, actor.UserId, actor.EmployeeId);
        }
        return null;
    }

    internal static ApprovalSourceCycle Cycle(SeparationRequest request) =>
        new(request.CompanyId, Code, request.Id, request.EmployeeId, request.SubmissionKey!.Value, request.SubmissionKey);
}

public sealed class SeparationApprovalProcessor(ISeparationRepository repository, IApprovalConsumerService approvals,
    SeparationApprovalAttempt attempt, TimeProvider clock)
{
    public async Task ProcessAsync(Guid company, Guid id, CancellationToken ct)
    {
        var item = await repository.FindAsync(company, id, true, ct);
        if (item is not { Pending: true, NextAttemptUtc: not null }) return;
        var cycle = SeparationApprovalSource.Cycle(item);
        attempt.Cycle = cycle;
        var now = clock.GetUtcNow().UtcDateTime;
        try
        {
            var status = await approvals.GetStatusAsync(cycle, ct);
            var receipt = status?.Request ?? (await approvals.SubmitAsync(
                new(company, cycle.ApplicationTypeCode, id, item.EmployeeId, cycle.SubmissionKey, cycle.CorrelationId), ct)).Request;
            if (item.ClosureIntent.HasValue && receipt.Status == ApprovalRequestStatus.Pending)
            {
                try { await approvals.CancelAsync(cycle, ct); }
                catch (InvalidOperationException)
                {
                    if ((await approvals.GetStatusAsync(cycle, ct))?.Request.Status == ApprovalRequestStatus.Pending) throw;
                }
            }
            item.Received(receipt.RequestId, now);
        }
        catch (ApprovalSubmissionRejectedException error)
        {
            item.Finish(null, item.ClosureIntent ?? SeparationState.Returned, item.ClosureReason ?? error.Message, now);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            item.Retry(now);
        }
        finally { attempt.Cycle = null; }
        await repository.SaveAsync(ct);
    }
}

public sealed class SeparationOutcomeHandler(ISeparationRepository repository) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => SeparationApprovalSource.Code;

    public async Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.RequestId == Guid.Empty || outcome.EventId == Guid.Empty)
            throw new ArgumentException("Invalid separation outcome.");
        var item = await repository.FindAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct)
            ?? throw new KeyNotFoundException();
        if (item.EmployeeId != outcome.ApplicantEmployeeId) throw new InvalidOperationException("Applicant mismatch.");
        if (item.SubmissionKey != outcome.SubmissionKey)
        {
            if (item.History.Any(x => x.SubmissionKey == outcome.SubmissionKey && x.ApprovalId == outcome.RequestId)) return;
            throw new InvalidOperationException("Approval cycle mismatch.");
        }
        if (item.ApprovalId.HasValue && item.ApprovalId != outcome.RequestId)
            throw new InvalidOperationException("Approval request mismatch.");
        if (!item.Pending) return;
        var result = outcome.Outcome switch
        {
            ApprovalOutcome.Approved => SeparationState.Approved,
            ApprovalOutcome.Rejected => SeparationState.Rejected,
            ApprovalOutcome.Cancelled => item.ClosureIntent ?? SeparationState.Cancelled,
            _ => throw new ArgumentException("Unknown separation outcome.")
        };
        item.Finish(outcome.RequestId, result, outcome.Outcome == ApprovalOutcome.Cancelled ? item.ClosureReason : null,
            outcome.OccurredAtUtc);
        await repository.SaveAsync(ct);
    }
}
