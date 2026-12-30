using Approvals.Domain;
using Organization.Application.Interfaces;

namespace Approvals.Application;

public sealed class ApprovalSubmissionService(IApprovalExecutionRepository requests, IApprovalWorkflowRepository workflows,
    IApprovalOrganizationDirectory organization, ApprovalSourceDirectory sources, TimeProvider clock)
{
    public async Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission submission, CancellationToken ct)
    {
        var cycle = new ApprovalSourceCycle(submission.CompanyId, submission.ApplicationTypeCode, submission.SourceRecordId,
            submission.ApplicantEmployeeId, submission.SubmissionKey, submission.CorrelationId);
        ApprovalSourceDirectory.ValidateKeys(cycle);
        var type = await sources.FindTypeAsync(cycle.ApplicationTypeCode, ct);
        if (!type.IsEnabled || !type.IsConsumerAvailable && !sources.IsRegistered(type.Code))
            throw new InvalidOperationException("Approval submissions are unavailable for this application type.");

        var companyId = submission.CompanyId;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(companyId, ct));
        return await requests.SubmitAsync<ApprovalSubmissionResult>(companyId, type.Id, submission.SourceRecordId, submission.SubmissionKey, async () =>
        {
            var source = await sources.AuthorizeAsync(type, cycle, ct);

            var existing = await requests.FindSubmissionAsync(companyId, submission.SubmissionKey, ct);
            if (existing is not null)
            {
                if (existing.ApplicationTypeId != type.Id || existing.SourceRecordId != source.SourceRecordId ||
                    existing.ApplicantEmployeeId != source.ApplicantEmployeeId)
                    throw new InvalidOperationException("That submission key belongs to a different approval cycle.");
                return new(ApprovalExecutionHistory.Receipt(existing), IsReplay: true);
            }

            if (!source.CanSubmit)
                throw new InvalidOperationException("The source application is not ready for approval submission.");
            if (await requests.HasPendingOrApprovedSourceAsync(companyId, type.Id, source.SourceRecordId, ct))
                throw new InvalidOperationException("The source application already has a pending or approved cycle.");

            var now = clock.GetUtcNow().UtcDateTime;
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
            var candidates = await workflows.ActiveAsync(companyId, type.Id, date, ct);
            var employeeIds = candidates.SelectMany(workflow => workflow.Levels).SelectMany(level => level.Approvers)
                .Select(approver => approver.ApproverEmployeeId).Append(source.ApplicantEmployeeId).Distinct().ToArray();
            var facts = (await organization.EmploymentsAsync(companyId, date, employeeIds, ct))
                .ToDictionary(employee => employee.EmployeeId, employee => new ApprovalEmployment(companyId, employee.EmployeeId,
                    employee.PersonId, employee.DepartmentId, employee.IsEligible));
            if (!facts.TryGetValue(source.ApplicantEmployeeId, out var applicant) || !applicant.IsEligible)
                throw new ApprovalSubmissionRejectedException("The applicant must have an eligible employment in the selected company.");

            ApprovalRequest request;
            try
            {
                request = ApprovalRequest.SnapshotSubmission(type, candidates, source.SourceRecordId, submission.SubmissionKey,
                    applicant, facts, now, zone, source.RequireIndependentApproval);
            }
            catch (InvalidOperationException error)
            {
                throw new ApprovalSubmissionRejectedException(error.Message, error);
            }

            requests.Add(request);
            var history = new ApprovalExecutionHistory(requests, request, submission.CorrelationId ?? Guid.NewGuid(),
                source.ActorUserId, source.ActorEmployeeId, now);
            history.Record(ApprovalEventType.RequestSubmitted);
            history.RecordLevelChanges(previous: null);
            return new(ApprovalExecutionHistory.Receipt(request), IsReplay: false);
        }, ct);
    }
}
