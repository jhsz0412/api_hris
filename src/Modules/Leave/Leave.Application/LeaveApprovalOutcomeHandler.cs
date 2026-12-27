using Approvals.Application;
using Leave.Domain;

namespace Leave.Application;

public sealed class LeaveApprovalOutcomeHandler(ILeaveApplicationRepository applications, ILeaveSubmissionStore submissions,
    LeaveSubmissionSettlement settlement) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => LeaveApproval.Code;

    public Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != LeaveApproval.Code || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("The event is not a valid Leave approval outcome.");
        return applications.WriteAsync(outcome.CompanyId, async () =>
        {
            var intent = await submissions.FindAsync(outcome.CompanyId, outcome.SubmissionKey, track: true, ct);
            if (intent is null || intent.ApplicationId != outcome.SourceRecordId || intent.EmployeeId != outcome.ApplicantEmployeeId ||
                intent.RequestId is Guid existing && existing != outcome.RequestId)
                throw new InvalidOperationException("The approval outcome does not match the saved Leave cycle.");
            if (await submissions.HasReceiptAsync(outcome.CompanyId, outcome.EventId, ct)) return false;

            var application = await applications.FindAsync(intent.CompanyId, intent.ApplicationId, track: true, ct);
            if (intent.FinishedAtUtc is null && application?.SubmissionKey == intent.Key)
            {
                var status = outcome.Outcome switch
                {
                    ApprovalOutcome.Approved => LeaveApplicationStatus.Approved,
                    ApprovalOutcome.Rejected => LeaveApplicationStatus.Rejected,
                    ApprovalOutcome.Cancelled => LeaveApplicationStatus.Cancelled,
                    _ => throw new ArgumentException("Unknown approval outcome.")
                };
                intent.RecordRequest(outcome.RequestId);
                await settlement.SettleAsync(intent, status == LeaveApplicationStatus.Approved, ct);
                application.ApplyOutcome(status);
                intent.Finish(outcome.OccurredAtUtc);
                applications.Record(application, LeaveApplicationEventKind.ApprovalApplied, outcome.OccurredAtUtc);
            }
            submissions.Add(new LeaveApprovalReceipt
            {
                CompanyId = intent.CompanyId, EventId = outcome.EventId, SubmissionKey = intent.Key,
                RequestId = outcome.RequestId, OccurredAtUtc = outcome.OccurredAtUtc
            });
            return true;
        }, ct);
    }
}
