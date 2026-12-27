using Approvals.Application;
using Leave.Domain;

namespace Leave.Application;

public sealed class LeaveApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => LeaveApproval.Code;
}

public sealed class LeaveApprovalSource(ILeaveSubmissionStore submissions, ILeaveApplicationRepository applications,
    ILeaveAccess access, LeaveApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public string ApplicationTypeCode => LeaveApproval.Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        if (attempt.LeaseToken is Guid lease)
        {
            if (attempt.CompanyId != companyId || attempt.ApplicationId != sourceRecordId) return null;
            var intent = await submissions.FindActiveAsync(companyId, sourceRecordId, ct);
            if (intent is null || intent.LeaseToken != lease || intent.Key != attempt.SubmissionKey || intent.FinishedAtUtc is not null)
                return null;
            return new(companyId, sourceRecordId, intent.EmployeeId, true, intent.SubmittedByUserId, intent.SubmittedByEmployeeId);
        }

        var actor = access.RequireCompany(LeavePermissions.ApplicationsRead, write: false);
        if (actor.CompanyId != companyId) return null;
        var app = await applications.FindAsync(companyId, sourceRecordId, track: false, ct);
        if (app?.SubmissionKey is null || app.EmployeeId != actor.EmployeeId &&
            !(actor.CanApplyForOthers && app.AuthorUserId == actor.UserId)) return null;
        return new(companyId, sourceRecordId, app.EmployeeId, CanSubmit: false);
    }
}
