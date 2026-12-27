using Approvals.Domain;
using Organization.Application.Interfaces;

namespace Approvals.Application;

public sealed class ApprovalSubmissionService(IApprovalExecutionRepository requests, IApprovalWorkflowRepository workflows,
    IApprovalOrganizationDirectory organization, IEnumerable<IApprovalSubmissionSource> sources, TimeProvider clock)
{
    public async Task<ApprovalSubmissionResult> SubmitAsync(ApprovalSubmission submission, CancellationToken ct)
    {
        if (submission.CompanyId == Guid.Empty || submission.SourceRecordId == Guid.Empty ||
            submission.ApplicantEmployeeId == Guid.Empty || submission.SubmissionKey == Guid.Empty ||
            submission.CorrelationId == Guid.Empty || string.IsNullOrWhiteSpace(submission.ApplicationTypeCode))
            throw new ArgumentException("Provide a company, application type, source record, applicant and submission key.");

        var code = submission.ApplicationTypeCode.Trim().ToUpperInvariant();
        var type = await workflows.ApplicationTypeAsync(code, ct)
            ?? throw new ArgumentException("Unknown approval application type.");
        if (!type.IsEnabled || !type.IsConsumerAvailable)
            throw new InvalidOperationException("Approval submissions are unavailable for this application type.");

        var adapters = sources.Where(source => source.ApplicationTypeCode == type.Code).ToArray();
        if (adapters.Length != 1)
            throw new InvalidOperationException("Exactly one source integration is required for this application type.");

        var companyId = submission.CompanyId;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await organization.TimeZoneAsync(companyId, ct));
        return await requests.SubmitAsync<ApprovalSubmissionResult>(companyId, type.Id, submission.SourceRecordId, submission.SubmissionKey, async () =>
        {
            var source = await adapters[0].FindAuthorizedAsync(companyId, submission.SourceRecordId, ct);
            if (source is null || source.CompanyId != companyId || source.SourceRecordId != submission.SourceRecordId ||
                source.ApplicantEmployeeId != submission.ApplicantEmployeeId)
                throw new UnauthorizedAccessException("The source application is unavailable for this applicant and company.");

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
                throw new InvalidOperationException("The applicant must have an eligible employment in the selected company.");

            var request = ApprovalRequest.SnapshotSubmission(type, candidates, source.SourceRecordId, submission.SubmissionKey,
                applicant, facts, now, zone);

            requests.Add(request);
            var history = new ApprovalExecutionHistory(requests, request, submission.CorrelationId ?? Guid.NewGuid(),
                source.ActorUserId, source.ActorEmployeeId, now);
            history.Record(ApprovalEventType.RequestSubmitted);
            history.RecordLevelChanges(previous: null);
            return new(ApprovalExecutionHistory.Receipt(request), IsReplay: false);
        }, ct);
    }
}
