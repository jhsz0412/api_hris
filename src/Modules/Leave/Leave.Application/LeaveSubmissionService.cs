using Approvals.Application;
using Leave.Domain;

namespace Leave.Application;

public sealed class LeaveSubmissionService(ILeaveAccess access, ILeaveApplicationRepository applications,
    LeaveApplicationService drafts, ILeaveBalanceRepository balances, ILeaveSubmissionStore submissions,
    LeaveSubmissionProcessor processor, IApprovalConsumerService approvals, TimeProvider clock)
{
    public async Task<LeaveApplicationDetails> SubmitAsync(Guid id, byte[] rowVersion, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsManage, write: true);
        var key = await applications.WriteAsync(actor.CompanyId, async () =>
        {
            var draft = await drafts.RequireVisibleAsync(actor, id, track: true, ct);
            if (draft.SubmissionKey is Guid committedKey) return committedKey;
            draft.RequireDraft();
            LeavePolicyService.CheckVersion(draft.RowVersion, rowVersion);
            var selections = draft.HasExplicitDays ? draft.Days.Select(day => new LeaveDaySelection(day.Date, day.Portion)).ToArray() : null;
            var (type, period, calculation) = await drafts.CalculateAsync(actor.CompanyId, draft.EmployeeId,
                draft.LeaveTypeId, draft.StartDate, draft.EndDate, selections, draft.Id, ct);
            if (type.RequiresAttachment && (await applications.AttachmentsAsync(actor.CompanyId, id, ct)).Length == 0)
                throw new ArgumentException("Add a supporting attachment before submitting this application.");

            var intent = new LeaveSubmissionIntent
            {
                CompanyId = actor.CompanyId, ApplicationId = id, EmployeeId = draft.EmployeeId, LeaveTypeId = type.Id,
                LeavePeriodId = period.Id, SubmittedByUserId = actor.UserId, SubmittedByEmployeeId = actor.EmployeeId,
                ReservedDays = type.RequiresBalance ? calculation.TotalDays : 0m, SubmittedAtUtc = clock.GetUtcNow().UtcDateTime
            };
            if (intent.ReservedDays > 0m)
            {
                var account = await balances.GetAccountAsync(actor.CompanyId, draft.EmployeeId, type.Id, period.Id, track: true, ct)
                    ?? throw new InvalidOperationException("There is no leave balance for this type and period.");
                balances.AddEntry(account.Reserve(id, intent.Key, intent.ReservedDays));
            }
            draft.SaveDraft(type.Id, period.Id, calculation, draft.Reason, draft.HasExplicitDays);
            draft.BeginSubmission(intent.Key);
            submissions.Add(intent);
            return intent.Key;
        }, ct);

        await processor.ProcessAsync(actor.CompanyId, key, ct);
        return await drafts.DescribeAsync(await drafts.RequireVisibleAsync(actor, id, track: false, ct), ct);
    }

    public async Task<LeaveApprovalProgress?> ProgressAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsRead, write: false);
        var app = await drafts.RequireVisibleAsync(actor, id, track: false, ct);
        if (app.SubmissionKey is not Guid key) return null;
        var progress = await approvals.GetStatusAsync(new(actor.CompanyId, LeaveApproval.Code, id, app.EmployeeId, key), ct);
        if (progress is null) return null;
        return new(progress.Request.RequestId, progress.Request.Status.ToString(), progress.DeliveryStatus.ToString(),
            (progress.Levels ?? []).Select(level => new LeaveApprovalLevel(level.Number, level.Name, level.Status,
                level.ApprovedTasks, level.TotalTasks)).ToArray());
    }
}
