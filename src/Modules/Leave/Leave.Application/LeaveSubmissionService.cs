using Approvals.Application;
using Leave.Domain;

namespace Leave.Application;

public sealed class LeaveSubmissionService(ILeaveAccess access, ILeaveApplicationRepository applications,
    LeaveApplicationService drafts, ILeaveBalanceRepository balances, ILeaveSubmissionStore submissions,
    LeaveSubmissionProcessor processor, IApprovalConsumerService approvals, LeaveApprovalAttempt attempt, TimeProvider clock,
    ILeaveCalendarProvider calendars)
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
            if (!draft.MatchesCalendar(calculation))
                throw new InvalidOperationException("The work calendar changed. Recalculate and save the draft before submitting.");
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
                var local = (await calendars.GetClockAsync(actor.CompanyId, ct)).LocalToday;
                var availableOn = draft.EndDate > local ? draft.EndDate : local;
                if (await balances.HasExpiredOvertimeCreditAsync(actor.CompanyId, draft.EmployeeId, type.Id, period.Id, availableOn, ct))
                    throw new InvalidOperationException("A CTO credit is expired by the requested leave date. Resolve the expiration before reserving this balance.");
                var account = await balances.GetAccountAsync(actor.CompanyId, draft.EmployeeId, type.Id, period.Id, track: true, ct)
                    ?? throw new InvalidOperationException("There is no leave balance for this type and period.");
                var entries = await balances.BalanceEntriesAsync(actor.CompanyId, [draft.EmployeeId], type.Id, period.Id, ct);
                var due = LeaveCreditBalances.Expiring(account, entries).Where(item => item.ExpiresOn < availableOn).Sum(item => item.Days);
                if (account.AvailableDays - due < intent.ReservedDays)
                    throw new InvalidOperationException("The unexpired leave balance is insufficient for the requested dates.");
                balances.AddEntry(account.Reserve(id, intent.Key, intent.ReservedDays));
            }
            draft.SaveDraft(type.Id, period.Id, calculation, draft.Reason, draft.HasExplicitDays);
            draft.BeginSubmission(intent.Key);
            submissions.Add(intent);
            applications.Record(draft, LeaveApplicationEventKind.RoutingStarted, intent.SubmittedAtUtc, actor.UserId);
            return intent.Key;
        }, ct);

        await processor.ProcessAsync(actor.CompanyId, key, ct);
        var application = await drafts.RequireVisibleAsync(actor, id, track: false, ct);
        return (await drafts.DescribeAsync(application, ct)) with { IsApplicant = application.EmployeeId == actor.EmployeeId };
    }

    public async Task<LeaveApprovalProgress?> ProgressAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsRead, write: false);
        var app = await drafts.RequireVisibleAsync(actor, id, track: false, ct);
        return await ProgressAsync(app, ct);
    }

    internal async Task<LeaveApprovalProgress?> ProgressAsync(LeaveApplication app, CancellationToken ct, bool administration = false)
    {
        if (app.SubmissionKey is not Guid key) return null;
        attempt.AdministrationRead = administration;
        ApprovalConsumerStatus? progress;
        try { progress = await approvals.GetStatusAsync(new(app.CompanyId, LeaveApproval.Code, app.Id, app.EmployeeId, key), ct); }
        finally { attempt.AdministrationRead = false; }
        if (progress is null) return null;
        return new(progress.Request.RequestId, progress.Request.Status.ToString(), progress.DeliveryStatus.ToString(),
            (progress.Levels ?? []).Select(level => new LeaveApprovalLevel(level.Number, level.Name, level.Status,
                level.ApprovedTasks, level.TotalTasks)).ToArray());
    }

    public async Task<LeaveApplicationDetails> CancelPendingAsync(Guid id, CancellationToken ct)
    {
        var actor = access.RequireCompany(LeavePermissions.ApplicationsCancel, write: true);
        var app = await applications.FindAsync(actor.CompanyId, id, track: false, ct);
        if (app is null || app.EmployeeId != actor.EmployeeId) throw new KeyNotFoundException("Leave application not found.");
        if (app.Status == LeaveApplicationStatus.Cancelled) return (await drafts.DescribeAsync(app, ct)) with { IsApplicant = true };
        if (app.SubmissionKey is not Guid key || app.Status is not (LeaveApplicationStatus.Pending or LeaveApplicationStatus.SubmissionPending))
            throw new InvalidOperationException("Only a pending leave application can be cancelled here.");

        attempt.ApplicantCancellation = true;
        try { await approvals.CancelAsync(new(actor.CompanyId, LeaveApproval.Code, id, app.EmployeeId, key), ct); }
        catch (KeyNotFoundException) { throw new InvalidOperationException("Approval routing is still pending. Try again after the request is created."); }
        finally { attempt.ApplicantCancellation = false; }
        // The outcome handler owns the status and balance update, including races with decisions.
        return (await drafts.DescribeAsync(await drafts.RequireVisibleAsync(actor, id, track: false, ct), ct)) with { IsApplicant = true };
    }
}
