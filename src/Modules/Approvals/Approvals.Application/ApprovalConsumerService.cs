using Approvals.Domain;
using Organization.Application.Interfaces;

namespace Approvals.Application;

public sealed class ApprovalConsumerService(ApprovalSubmissionService submissions, IApprovalExecutionRepository requests,
    ApprovalSourceDirectory sources, IApprovalOrganizationDirectory organization, TimeProvider clock) : IApprovalConsumerService
{
    public Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission submission, CancellationToken ct) =>
        submissions.SubmitAsync(submission, ct);

    public async Task<ApprovalConsumerStatus?> GetStatusAsync(ApprovalSourceCycle cycle, CancellationToken ct)
    {
        var (type, _) = await AuthorizeAsync(cycle, ct);
        var request = await FindCycleAsync(type, cycle, ct);
        return request is null ? null : await StatusAsync(request, ct);
    }

    public async Task<ApprovalConsumerStatus> CancelAsync(ApprovalSourceCycle cycle, CancellationToken ct)
    {
        var (type, source) = await AuthorizeAsync(cycle, ct);
        if (!source.CanCancel) throw new UnauthorizedAccessException("The owning module has not authorized cancellation.");
        var request = await FindCycleAsync(type, cycle, ct) ?? throw new KeyNotFoundException("Approval cycle not found.");
        var cancelled = await requests.ChangeRequestAsync(cycle.CompanyId, request.Id, async () =>
        {
            var current = await requests.GetRequestAsync(cycle.CompanyId, request.Id, track: true, ct)
                ?? throw new KeyNotFoundException("Approval cycle not found.");
            ApprovalExecutionHistory.Cancel(requests, current, cycle.CorrelationId ?? Guid.NewGuid(),
                source.ActorUserId, source.ActorEmployeeId, clock.GetUtcNow().UtcDateTime);
            return current;
        }, ct);
        return await StatusAsync(cancelled, ct);
    }

    private async Task<(ApprovalApplicationType Type, ApprovalSourceRecord Source)> AuthorizeAsync(
        ApprovalSourceCycle cycle, CancellationToken ct)
    {
        ApprovalSourceDirectory.ValidateKeys(cycle);
        var type = await sources.FindTypeAsync(cycle.ApplicationTypeCode, ct);
        await organization.TimeZoneAsync(cycle.CompanyId, ct);
        var source = await sources.AuthorizeAsync(type, cycle, ct);
        return (type, source);
    }

    private async Task<ApprovalRequest?> FindCycleAsync(ApprovalApplicationType type, ApprovalSourceCycle cycle, CancellationToken ct)
    {
        var request = await requests.FindSubmissionAsync(cycle.CompanyId, cycle.SubmissionKey, ct);
        if (request is not null && (request.ApplicationTypeId != type.Id || request.SourceRecordId != cycle.SourceRecordId ||
            request.ApplicantEmployeeId != cycle.ApplicantEmployeeId))
            throw new InvalidOperationException("That submission key belongs to a different approval cycle.");
        return request;
    }

    private async Task<ApprovalConsumerStatus> StatusAsync(ApprovalRequest request, CancellationToken ct)
    {
        var snapshot = await requests.GetRequestAsync(request.CompanyId, request.Id, track: false, ct)
            ?? throw new KeyNotFoundException("Approval cycle not found.");
        var delivery = snapshot.Status == ApprovalRequestStatus.Pending
            ? null : await requests.GetOutcomeAsync(snapshot.CompanyId, snapshot.Id, ct);
        var status = snapshot.Status == ApprovalRequestStatus.Pending ? ApprovalDeliveryStatus.NotReady
            : delivery is null ? ApprovalDeliveryStatus.NotRecorded
            : delivery.ProcessedAtUtc.HasValue ? ApprovalDeliveryStatus.Applied : ApprovalDeliveryStatus.AwaitingConsumer;
        var levels = snapshot.Levels.OrderBy(level => level.LevelNumber)
            .Select(level => new ApprovalConsumerLevel(level.LevelNumber, level.NameSnapshot, level.Status.ToString(),
                level.Tasks.Count(task => task.Status == ApprovalTaskStatus.Approved), level.Tasks.Count)).ToArray();
        return new(ApprovalExecutionHistory.Receipt(snapshot), snapshot.SubmittedAtUtc, snapshot.CompletedAtUtc,
            status, delivery?.ProcessedAtUtc, levels);
    }
}
