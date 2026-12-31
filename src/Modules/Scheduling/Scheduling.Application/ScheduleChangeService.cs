using Approvals.Application;
using Organization.Application.Interfaces;
using Scheduling.Domain;

namespace Scheduling.Application;

public sealed class ScheduleChangeService(ISchedulingAccess access, ISchedulingStore store, ScheduleChangePlanner planner,
    ScheduleChangeProcessor processor, ScheduleChangeAttempt attempt, IApprovalConsumerService approvals,
    ILeaveOrganizationDirectory organization, IScheduleOvertimeCheck overtime, TimeProvider clock)
{
    public async Task<ScheduleChangeOptions> OptionsAsync(CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.ChangesRead, false);
        var (today, _) = await planner.BusinessClockAsync(actor.CompanyId, ct);
        var shifts = await store.ShiftsAsync(actor.CompanyId, ct);
        var roster = actor.CanApplyForOthers || actor.CanOverride
            ? await organization.EmploymentsAsync(actor.CompanyId, today, null, ct) : [];
        return new(actor.EmployeeId, today, roster.Select(row => new EmployeeScheduleChoice(row.EmployeeId,
            row.Name, row.EmployeeNumber, row.DepartmentId)).ToArray(),
            shifts.Where(shift => shift.IsActive).Select(ShiftService.Describe).ToArray());
    }

    public async Task<ScheduleChangeView[]> ListAsync(CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.ChangesRead, false);
        return (await store.ChangesAsync(actor.CompanyId, actor.EmployeeId, actor.CanApplyForOthers ? actor.UserId : null,
            actor.CanOverride, ct)).Select(row => Describe(row, actor)).ToArray();
    }

    public async Task<ScheduleChangeDetail> DetailsAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.ChangesRead, false);
        var row = await FindVisibleAsync(actor, id, false, ct);
        return new(Describe(row, actor), await store.HistoryAsync(actor.CompanyId, id, ct));
    }

    public async Task<ScheduleChangePreview> PreviewAsync(ScheduleChangeInput input, bool hr, CancellationToken ct)
    {
        var actor = access.Require(hr ? SchedulingPermissions.OverridesManage : SchedulingPermissions.ChangesManage, true);
        var employee = Applicant(actor, input.EmployeeId, hr);
        var shift = ProposedShift(input, hr);
        var plan = await planner.PlanAsync(actor.CompanyId, employee, input.WorkDate, input.OriginalRevisionId, shift,
            input.AuthorizeHolidayWork, requireActiveShift: true, ct);
        var shiftIds = new[] { plan.Original.ShiftRevisionId, plan.Proposed.ShiftRevisionId }
            .OfType<Guid>().Distinct().ToArray();
        var shiftLookup = shiftIds.Length == 0
            ? []
            : (await store.ShiftRevisionsAsync(actor.CompanyId, shiftIds, ct)).ToDictionary(row => row.Id);
        var original = EmployeeScheduleCalendar.Describe(plan.Original, true,
            plan.Original.ShiftRevisionId is Guid originalShift ? shiftLookup.GetValueOrDefault(originalShift) : null);
        var proposed = EmployeeScheduleCalendar.Describe(plan.Proposed, false,
            plan.Proposed.ShiftRevisionId is Guid proposedShift ? shiftLookup.GetValueOrDefault(proposedShift) : null);
        var overtimeRows = await overtime.OpenAsync(actor.CompanyId, [employee], input.WorkDate, input.WorkDate, ct);
        var reconciliation = overtimeRows.Select(row =>
        {
            var status = string.IsNullOrWhiteSpace(row.State) ? "Open" : row.State!;
            var message = $"An existing {status.ToLowerInvariant()} overtime request on {row.WorkDate:yyyy-MM-dd} overlaps this schedule change and requires authorized reconciliation.";
            return new ScheduleReconciliationItem("Overtime", hr ? row.RequestId : Guid.Empty, row.EmployeeId, row.WorkDate, status,
                message, row.WorkDate, row.WorkDate);
        }).Distinct().ToArray();
        return new(original, proposed, reconciliation, reconciliation.Length > 0);
    }

    public async Task<ScheduleChangeView> SaveAsync(Guid? id, ScheduleChangeInput input, bool hr, CancellationToken ct)
    {
        var actor = access.Require(hr ? SchedulingPermissions.OverridesManage : SchedulingPermissions.ChangesManage, true);
        var employee = Applicant(actor, input.EmployeeId, hr);
        var shift = ProposedShift(input, hr);
        if (input.OriginalRevisionId == Guid.Empty) throw new ArgumentException("Preview the current schedule before saving.");
        var saved = await store.WriteAsync(actor.CompanyId, async () =>
        {
            var row = id is Guid key ? await FindVisibleAsync(actor with { CanOverride = false }, key, true, ct) :
                new ScheduleChangeApplication { CompanyId = actor.CompanyId, AuthorUserId = actor.UserId, EmployeeId = employee };
            row.RequireDraft();
            if (row.EmployeeId != employee) throw new ArgumentException("The applicant cannot be changed.");
            if (id.HasValue) ShiftService.CheckVersion(row.RowVersion, input.RowVersion);
            await planner.PlanAsync(actor.CompanyId, employee, input.WorkDate, input.OriginalRevisionId, shift,
                input.AuthorizeHolidayWork, requireActiveShift: true, ct);
            row.Draft(input.WorkDate, input.OriginalRevisionId, shift, input.Reason, input.AuthorizeHolidayWork);
            if (!id.HasValue) store.Add(row);
            if (hr)
            {
                var revision = await planner.ApplyAsync(row, ct, input.AcknowledgeReconciliation);
                row.Complete(ScheduleApprovalStatus.DirectOverride, revision, null);
            }
            Record(row, hr ? "Direct override applied" : "Draft saved", actor.UserId);
            return row;
        }, ct);
        return Describe(saved, actor);
    }

    public async Task<ScheduleChangeView> SubmitAsync(Guid id, ScheduleChangeVersion input, CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.ChangesManage, true);
        await store.WriteAsync(actor.CompanyId, async () =>
        {
            var row = await FindVisibleAsync(actor with { CanOverride = false }, id, true, ct);
            if (row.SubmissionKey.HasValue) return false;
            row.RequireDraft();
            ShiftService.CheckVersion(row.RowVersion, input.RowVersion);
            await planner.PlanAsync(row.CompanyId, row.EmployeeId, row.WorkDate, row.OriginalRevisionId, row.ProposedShiftRevisionId,
                holidayWork: false, requireActiveShift: true, ct);
            row.Submit(actor.UserId, actor.EmployeeId, clock.GetUtcNow().UtcDateTime);
            Record(row, "Submission saved", actor.UserId);
            return true;
        }, ct);
        await processor.ProcessAsync(actor.CompanyId, id, ct);
        return Describe(await FindVisibleAsync(actor, id, false, ct), actor);
    }

    public async Task<ScheduleChangeView> CancelAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.ChangesCancel, true);
        var row = await store.ChangeAsync(actor.CompanyId, id, false, ct);
        if (row is null || row.EmployeeId != actor.EmployeeId) throw new KeyNotFoundException("Change Schedule application not found.");
        if (row.ApprovalStatus == ScheduleApprovalStatus.Cancelled) return Describe(row, actor);
        if (row.SubmissionKey is not Guid key || row.ApprovalStatus is not (ScheduleApprovalStatus.Pending or ScheduleApprovalStatus.SubmissionPending))
            throw new InvalidOperationException("Only pending approval requests can be cancelled.");
        attempt.Cancelling = true;
        try { await approvals.CancelAsync(new(row.CompanyId, ScheduleChangeApproval.Code, id, row.EmployeeId, key, key), ct); }
        catch (KeyNotFoundException) { throw new InvalidOperationException("Approval routing is still pending. Try again after the request is created."); }
        finally { attempt.Cancelling = false; }
        return Describe(await FindVisibleAsync(actor, id, false, ct), actor);
    }

    public async Task<ScheduleChangeView> DismissAsync(Guid id, ScheduleChangeResolution input, CancellationToken ct)
    {
        var actor = access.Require(SchedulingPermissions.OverridesManage, true);
        var saved = await store.WriteAsync(actor.CompanyId, async () =>
        {
            var row = await FindVisibleAsync(actor, id, true, ct);
            ShiftService.CheckVersion(row.RowVersion, input.RowVersion);
            row.Dismiss();
            Record(row, "Conflict dismissed", actor.UserId, ScheduleChangeApplication.ReasonText(input.Reason));
            return row;
        }, ct);
        return Describe(saved, actor);
    }

    private async Task<ScheduleChangeApplication> FindVisibleAsync(SchedulingActor actor, Guid id, bool track, CancellationToken ct)
    {
        var row = await store.ChangeAsync(actor.CompanyId, id, track, ct);
        if (row is null || !Visible(row, actor)) throw new KeyNotFoundException("Change Schedule application not found.");
        return row;
    }

    internal static bool Visible(ScheduleChangeApplication row, SchedulingActor actor) =>
        row.EmployeeId == actor.EmployeeId || actor.CanApplyForOthers && row.AuthorUserId == actor.UserId || actor.CanOverride;

    private static Guid Applicant(SchedulingActor actor, Guid? employee, bool hr)
    {
        if (employee is Guid id && (id == actor.EmployeeId || actor.CanApplyForOthers || hr)) return id;
        if (employee.HasValue) throw new UnauthorizedAccessException();
        return actor.EmployeeId ?? throw new UnauthorizedAccessException("Select an eligible company employment.");
    }

    private static Guid? ProposedShift(ScheduleChangeInput input, bool hr)
    {
        if (input.IsRest == input.ShiftRevisionId.HasValue || input.ShiftRevisionId == Guid.Empty ||
            input.AuthorizeHolidayWork && (!hr || input.IsRest))
            throw new ArgumentException("Choose one shift or rest. Only HR may authorize work on a holiday.");
        return input.ShiftRevisionId;
    }

    private void Record(ScheduleChangeApplication row, string action, Guid actor, string? details = null) =>
        store.Add(new ScheduleChangeEvent(row.CompanyId, row.Id, action, clock.GetUtcNow().UtcDateTime, actor, details));

    private static ScheduleChangeView Describe(ScheduleChangeApplication row, SchedulingActor actor) =>
        new(row.Id, row.EmployeeId, row.WorkDate, row.OriginalRevisionId, row.ProposedShiftRevisionId, row.Reason, row.ApprovalStatus.ToString(),
            row.ApplicationStatus.ToString(), row.ApprovalRequestId, row.AppliedRevisionId, row.Conflict, row.RowVersion,
            row.EmployeeId == actor.EmployeeId && row.ApprovalStatus is (ScheduleApprovalStatus.Pending or ScheduleApprovalStatus.SubmissionPending));
}
