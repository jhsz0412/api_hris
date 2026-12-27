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

        var permission = attempt.ApplicantCancellation ? LeavePermissions.ApplicationsCancel
            : attempt.AdministrationRead ? LeavePermissions.AdministrationRead : LeavePermissions.ApplicationsRead;
        var actor = access.RequireCompany(permission, write: attempt.ApplicantCancellation);
        if (actor.CompanyId != companyId) return null;
        var app = await applications.FindAsync(companyId, sourceRecordId, track: false, ct);
        if (app?.SubmissionKey is null) return null;
        var own = app.EmployeeId == actor.EmployeeId;
        var visible = attempt.ApplicantCancellation ? own
            : own || attempt.AdministrationRead || actor.CanApplyForOthers && app.AuthorUserId == actor.UserId;
        return visible ? new(companyId, sourceRecordId, app.EmployeeId, CanSubmit: false,
            actor.UserId, actor.EmployeeId, CanCancel: attempt.ApplicantCancellation) : null;
    }
}
