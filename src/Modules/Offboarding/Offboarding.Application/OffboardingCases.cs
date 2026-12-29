using Offboarding.Domain;

namespace Offboarding.Application;

public sealed record OffboardingSource(SeparationSource Kind, Guid Id, Guid EmployeeId, string Name, DateOnly? Date, Guid? ReasonId = null, DateOnly? LastWorkingDay = null);
public interface IOffboardingSourceDirectory
{
    Task<OffboardingSource[]> DiscoverAsync(Guid company, CancellationToken ct);
    Task<bool> HasOpenOnboardingAsync(Guid company, Guid employee, CancellationToken ct);
}

public interface IOffboardingRepository
{
    Task<OffboardingCase[]> ListAsync(Guid company, Guid? employee, bool tasks, CancellationToken ct);
    Task<OffboardingCase?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct);
    Task<OffboardingCase[]> DueForExecutionAsync(Guid company, DateOnly today, CancellationToken ct);
    void Add(OffboardingCase item);
    void AddInterview(ExitInterview item);
    void AddObligation(OffboardingObligation item);
    Task SaveAsync(CancellationToken ct);
}

public sealed record OffboardingObligationDraft(OffboardingObligationKind Kind, string ReferenceKey,
    string Description, Guid? TaskId = null);

public interface IOffboardingExecutionGateway
{
    Task<OffboardingObligationDraft[]> ReconcileContractsAsync(OffboardingCase item, string executionReference, CancellationToken ct);
    Task<OffboardingObligationDraft[]> ReconcileLeaveAsync(OffboardingCase item, string executionReference, CancellationToken ct);
    Task<OffboardingObligationDraft[]> ReconcileSchedulingAsync(OffboardingCase item, string executionReference, CancellationToken ct);
    Task SeparateAsync(OffboardingCase item, string executionReference, CancellationToken ct);
    Task RevokeAccessAsync(OffboardingCase item, string executionReference, CancellationToken ct);
}

public sealed record StartOffboarding(Guid EmployeeId, SeparationSource Source, Guid? SourceId,
    Guid ReasonId, DateOnly LastWorkingDay, DateOnly EffectiveDate, DateOnly TargetDate, Guid CoordinatorId,
    Guid? TemplateId, string? Authorization);
public sealed record OffboardingOptions(OffboardingEmployment[] Employees, Choice[] Reasons, OffboardingSource[] Sources,
    DateOnly Today, Choice[] Departments);
public sealed record ApplicableClearance(Guid Id, string Name, bool Suggested);
public sealed record ClearanceView(Guid Id, int Order, string Name, string? Instructions, string Responsibility,
    Guid AssigneeId, string? AssigneeName, Guid? ResponsibleDepartmentId, string? ResponsibleDepartmentName,
    DateOnly DueDate, bool Mandatory, string Verification, string Category, string Status, bool RequiresSource,
    bool SourceReady, bool Overdue, Guid? ResolvedByUserId, DateTime? ResolvedAtUtc, string? Remarks);
public sealed record ClearanceHistoryView(Guid? TaskId, string Action, Guid ActorUserId, DateTime AtUtc, string? Remarks);
public sealed record ExitInterviewView(Guid Id, DateOnly? InterviewDate, string? Interviewer, string? Reason,
    string? WhatWentWell, string? WhatCouldImprove, string? Suggestions, int? OverallRating, int? ManagementRating,
    int? WorkEnvironmentRating, string? Comments, string? HrNotes, bool HasHrNotes, string Status,
    Guid? SubmittedByUserId, DateTime? SubmittedAtUtc, Guid? ReviewedByUserId, DateTime? ReviewedAtUtc,
    Guid? ClosedByUserId, DateTime? ClosedAtUtc, byte[] RowVersion)
{
    public static ExitInterviewView From(ExitInterview item, bool confidential, bool employee) => new(
        item.Id, item.InterviewDate, item.Interviewer, item.Reason, item.WhatWentWell, item.WhatCouldImprove,
        item.Suggestions, item.OverallRating, item.ManagementRating, item.WorkEnvironmentRating, item.Comments,
        confidential && !employee ? item.HrNotes : null,
        !employee && !string.IsNullOrWhiteSpace(item.HrNotes), item.Status.ToString(),
        item.SubmittedBy, item.SubmittedAtUtc, item.ReviewedBy, item.ReviewedAtUtc, item.ClosedBy, item.ClosedAtUtc,
        item.RowVersion);
}
public sealed record ObligationView(Guid Id, string Kind, string ReferenceKey, Guid? TaskId, string Description,
    string Status, Guid CreatedByUserId, DateTime CreatedAtUtc, Guid? ResolvedByUserId, DateTime? ResolvedAtUtc,
    string? Remarks, byte[] RowVersion);
public sealed record FinalPayHandoffView(string Status, string? Reference, string? Notes,
    Guid? UpdatedByUserId, DateTime? UpdatedAtUtc, bool Ready);
public sealed record OffboardingCount(string Label, int Count);
public sealed record OffboardingOverviewItem(string Source, Guid Id, string EmployeeName, DateOnly EffectiveDate,
    string Status, int PendingTasks);
public sealed record OffboardingOverview(int PendingRequests, int UpcomingSeparations, int ActiveCases,
    int PendingTasks, int OverdueTasks, int CompletedClearances, int ExecutedSeparations,
    int UnresolvedFollowUps, OffboardingOverviewItem[] Upcoming, OffboardingCount[] ByType,
    OffboardingCount[] ByDepartment, OffboardingCount[] ByPeriod);
public sealed record OffboardingView(Guid Id, Guid EmployeeId, string? EmployeeName, Guid ReasonId, Guid? DepartmentId, string? Coordinator,
    DateOnly LastWorkingDay, DateOnly EffectiveDate, DateOnly TargetDate, string Source, Guid? SourceId,
    string Status, string TemplateName, int TemplateRevision, bool OpenOnboarding, byte[] RowVersion, ClearanceView[] Tasks,
    ClearanceHistoryView[] History, int TotalTasks, int CompletedTasks, int WaivedTasks, int OverdueTasks,
    ExitInterviewView? ExitInterview, Guid? ReviewedByUserId, DateTime? ReviewedAtUtc, string? ReviewRemarks,
    string? ExecutionReference, Guid? ExecutedByUserId, DateTime? ExecutedAtUtc, DateTime? ExecutionStartedAtUtc,
    int ExecutionAttempts, string? ExecutionLastError, bool ExecutionDue, bool ContractsCompleted, bool LeaveCompleted,
    bool SchedulingCompleted, bool SeparationCompleted, bool AccessCompleted,
    Guid? ClosedByUserId, DateTime? ClosedAtUtc, string? ClosureRemarks, DateTime? CancelledAtUtc, string? CancelReason,
    FinalPayHandoffView FinalPay, ObligationView[] Obligations, int OpenObligations, bool CanClose);
public sealed record TaskAction(string Action, string? Remarks, Guid? AssignedEmployeeId, Guid? ResponsibleDepartmentId, byte[] RowVersion);
public sealed record ReviewInput(string? Action, string? Remarks, byte[] RowVersion);
public sealed record CancelInput(string? Reason, byte[] RowVersion);
public sealed record ExecutionInput(byte[]? RowVersion);
public sealed record FinalPayInput(string? Status, string? Reference, string? Notes, byte[] RowVersion);
public sealed record ObligationAction(string? Action, string? Remarks, byte[] RowVersion);
public sealed record ClosureInput(string? Remarks, byte[] RowVersion);
public sealed record ExitInterviewInput(string? Action, DateOnly? InterviewDate, string? Interviewer, string? Reason,
    string? WhatWentWell, string? WhatCouldImprove, string? Suggestions, int? OverallRating, int? ManagementRating,
    int? WorkEnvironmentRating, string? Comments, string? HrNotes, byte[]? RowVersion);

public sealed record ClearanceReadiness(bool ContractClosed, bool AccountInactive, bool LeaveReviewed,
    bool ScheduleReviewed, IReadOnlySet<Guid> Documents)
{
    public static ClearanceReadiness Empty { get; } = new(false, false, false, false, new HashSet<Guid>());

    public bool Meets(ClearanceTask task) => task.Verification switch
    {
        TaskVerification.ContractClosed => ContractClosed,
        TaskVerification.DocumentRequirement => task.DocumentTypeId is Guid id && Documents.Contains(id),
        TaskVerification.AccountReview => AccountInactive,
        TaskVerification.LeaveReview => LeaveReviewed,
        TaskVerification.SchedulingReview => ScheduleReviewed,
        _ => false
    };
}

public interface IOffboardingReadiness
{
    Task<ClearanceReadiness> CheckAsync(OffboardingCase item, CancellationToken ct);
}

public sealed partial class OffboardingCaseService(IOffboardingRepository cases, ISeparationRepository requests,
    ITemplateRepository templates, IOffboardingAccess access, ISeparationDirectory directory,
    IOffboardingDirectory templateDirectory, IOffboardingSourceDirectory sources, IOffboardingReadiness readiness,
    IOffboardingExecutionGateway gateway, TimeProvider clock)
{
    public async Task<OffboardingView[]> ListAsync(Guid? employee, CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Read, false).CompanyId;
        var roster = (await directory.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        var today = await directory.TodayAsync(company, ct);
        var departments = (await templateDirectory.DepartmentsAsync(company, ct)).ToDictionary(x => x.Id, x => x.Name);
        var items = await cases.ListAsync(company, employee, true, ct);
        var views = new List<OffboardingView>(items.Length);
        var confidential = access.Has(OffboardingPermissions.Confidential, false);
        foreach (var item in items)
            views.Add(View(item, roster, false, false, today, await readiness.CheckAsync(item, ct), departments,
                confidential, false));
        return views.ToArray();
    }

    public async Task<OffboardingView> DetailAsync(Guid id, CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Read, false).CompanyId;
        var item = await cases.FindAsync(company, id, false, ct) ?? throw new KeyNotFoundException();
        return await DetailViewAsync(item, ct);
    }

    public async Task<OffboardingOptions> OptionsAsync(CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Manage, false).CompanyId;
        var all = await cases.ListAsync(company, null, false, ct);
        var linked = all.Where(x => x.Status != OffboardingCaseState.Cancelled && x.SourceId.HasValue)
            .Select(x => (x.Source, x.SourceId!.Value)).ToHashSet();
        var employees = await directory.EmployeesAsync(company, ct);
        var openEmployees = all.Where(x => x.Status != OffboardingCaseState.Cancelled).Select(x => x.EmployeeId).ToHashSet();
        var authorized = (await requests.ListAsync(company, null, ct)).Where(x => x.DulyAuthorized)
            .Select(x => new OffboardingSource(SeparationSource.Request, x.Id, x.EmployeeId,
                $"Separation request · {x.Requested:yyyy-MM-dd}", x.EffectiveDate, x.ReasonId, x.LastWorkingDay));
        var available = authorized.Concat(await sources.DiscoverAsync(company, ct))
            .Where(x => !linked.Contains((x.Kind, x.Id)) && !openEmployees.Contains(x.EmployeeId) &&
                employees.Any(employee => employee.Id == x.EmployeeId && employee.Eligible)).ToArray();
        return new(employees.Where(x => x.Eligible).ToArray(), await directory.ReasonsAsync(company, ct),
            available, await directory.TodayAsync(company, ct), await templateDirectory.DepartmentsAsync(company, ct));
    }

    public async Task<ApplicableClearance[]> ApplicableAsync(Guid employeeId, Guid reason, CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Manage, false).CompanyId;
        var employee = (await directory.EmployeesAsync(company, ct)).SingleOrDefault(x => x.Id == employeeId && x.Eligible)
            ?? throw new KeyNotFoundException();
        var matches = Applicable(await templates.ListAsync(company, ct), employee, reason);
        return matches.Select((x, i) => new ApplicableClearance(x.Id, x.Name, i == 0 && UniqueTop(matches))).ToArray();
    }

    public async Task<OffboardingView> InitializeAsync(StartOffboarding input, CancellationToken ct)
    {
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var company = actor.CompanyId;
        var roster = (await directory.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        if (roster.GetValueOrDefault(input.EmployeeId) is not { Eligible: true } employee ||
            roster.GetValueOrDefault(input.CoordinatorId) is not { Eligible: true })
            throw new ArgumentException("Choose an eligible company employment and coordinator.");
        var all = await cases.ListAsync(company, employee.Id, false, ct);
        if (all.Any(x => x.Status != OffboardingCaseState.Cancelled))
            throw new InvalidOperationException("Offboarding already exists for this employment or source.");

        var (reason, last, effective, basis) = await ResolveSourceAsync(input, company, ct);
        if (last < employee.StartDate || !(await directory.ReasonsAsync(company, ct)).Any(x => x.Id == reason))
            throw new ArgumentException("Select a recognized separation type and valid employment dates.");
        var matches = Applicable(await templates.ListAsync(company, ct), employee, reason);
        var template = input.TemplateId.HasValue ? matches.SingleOrDefault(x => x.Id == input.TemplateId)
            : UniqueTop(matches) ? matches[0] : null;
        if (template is null) throw new ArgumentException("Choose an applicable template. Equally specific templates require explicit selection.");
        var record = new OffboardingCase(company, employee.Id, reason, last, effective, input.TargetDate, input.CoordinatorId,
            employee.SupervisorId, input.Source, input.SourceId, actor.UserId, basis, clock.GetUtcNow().UtcDateTime, template);
        if (record.Tasks.Any(task => roster.GetValueOrDefault(task.AssigneeId) is not { Eligible: true }))
            throw new ArgumentException("The template references an unavailable company employment.");
        cases.Add(record);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(record, ct);
    }

    public async Task<OffboardingView> ChangeTaskAsync(Guid id, Guid taskId, TaskAction input, CancellationToken ct)
    {
        var action = input.Action?.Trim().ToLowerInvariant();
        if (action is not ("start" or "complete" or "reassign" or "waive" or "reopen"))
            throw new ArgumentException("Select a valid task action.");
        var changeManagement = action is "reassign" or "waive" or "reopen";
        var actor = access.Require(changeManagement ? OffboardingPermissions.Manage : OffboardingPermissions.Act, true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        item.RequireEditable(input.RowVersion);
        var task = item.Tasks.SingleOrDefault(x => x.Id == taskId) ?? throw new KeyNotFoundException();
        if (!changeManagement && actor.EmployeeId != task.AssigneeId && !access.Has(OffboardingPermissions.Manage, true))
            throw new UnauthorizedAccessException();

        var roster = (await directory.EmployeesAsync(actor.CompanyId, ct)).ToDictionary(x => x.Id);
        var now = clock.GetUtcNow().UtcDateTime;
        var historyRemarks = input.Remarks;
        switch (action)
        {
            case "reassign":
                if (input.AssignedEmployeeId is not Guid assignee || !roster.TryGetValue(assignee, out var employee) || !employee.Eligible)
                    throw new ArgumentException("Select an eligible company employment.");
                if (input.ResponsibleDepartmentId is Guid department &&
                    !(await templateDirectory.DepartmentsAsync(actor.CompanyId, ct)).Any(x => x.Id == department))
                    throw new ArgumentException("Select an active department from this company.");
                task.Reassign(assignee, input.ResponsibleDepartmentId);
                break;
            case "start":
                task.Start();
                break;
            case "complete":
                if (task.Verification == TaskVerification.Acknowledgment && actor.EmployeeId != task.AssigneeId)
                    throw new InvalidOperationException("The offboarded employee must acknowledge this task.");
                var ready = !task.RequiresSource || (await readiness.CheckAsync(item, ct)).Meets(task);
                task.Complete(actor.UserId, now, input.Remarks, ready);
                historyRemarks = task.Remarks;
                break;
            case "waive":
                var lostSource = task.RequiresSource && task.Status == ClearanceTaskStatus.Completed &&
                    !(await readiness.CheckAsync(item, ct)).Meets(task);
                task.Waive(actor.UserId, now, input.Remarks, lostSource);
                historyRemarks = task.Remarks;
                break;
            case "reopen":
                historyRemarks = input.Remarks?.Trim();
                if (string.IsNullOrEmpty(historyRemarks))
                    throw new ArgumentException("A reopening reason is required.");
                if (historyRemarks.Length > 2000)
                    throw new ArgumentException("Text must be 2000 characters or fewer.");
                task.Reopen();
                break;
        }
        item.RecordTaskChange(task, action, actor.UserId, now, historyRemarks);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, roster, ct);
    }

    public async Task<OffboardingView> ReviewAsync(Guid id, ReviewInput input, CancellationToken ct)
    {
        var action = input.Action?.Trim().ToLowerInvariant();
        if (action is not ("approve" or "reopen"))
            throw new ArgumentException("Select a valid review action.");
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        item.CheckVersion(input.RowVersion);
        var now = clock.GetUtcNow().UtcDateTime;
        if (action == "reopen")
        {
            item.ReopenReview(actor.UserId, now, input.Remarks);
            foreach (var obligation in item.Obligations.Where(x =>
                         x.Status == OffboardingObligationStatus.Open && x.Kind == OffboardingObligationKind.TaskFollowUp))
                obligation.Resolve(actor.UserId, now, "Review reopened for checklist correction.");
            await cases.SaveAsync(ct);
            return await DetailViewAsync(item, ct);
        }
        if (item.Status != OffboardingCaseState.Open)
            throw new InvalidOperationException("Only open offboarding cases can be reviewed.");
        var source = await readiness.CheckAsync(item, ct);
        var resolvedTaskIds = new HashSet<Guid>();
        foreach (var task in item.Tasks)
        {
            var resolved = task.Status == ClearanceTaskStatus.Waived && task.HasValidWaiver ||
                task.Status == ClearanceTaskStatus.Completed && (!task.RequiresSource || source.Meets(task));
            if (task.Mandatory && !resolved)
                throw new InvalidOperationException(
                    $"Mandatory task '{task.Name}' must be completed with a ready source or validly waived before review.");
            if (task.Mandatory || resolved)
            {
                if (resolved) resolvedTaskIds.Add(task.Id);
                continue;
            }
            var key = task.Id.ToString();
            var description = $"Follow up checklist task '{task.Name}' (due {task.DueDate:yyyy-MM-dd}, status {task.Status}).";
            if (description.Length > 2000) description = description[..2000];
            var existing = item.Obligations.FirstOrDefault(x =>
                x.Kind == OffboardingObligationKind.TaskFollowUp && x.ReferenceKey == key);
            if (existing is null)
            {
                var created = item.AddObligation(OffboardingObligationKind.TaskFollowUp, key, description, task.Id,
                    actor.UserId, now);
                cases.AddObligation(created);
            }
            else if (existing.Status != OffboardingObligationStatus.Open)
            {
                existing.Reopen(actor.UserId, now, "Task remains unresolved at review.");
            }
        }
        foreach (var obligation in item.Obligations.Where(x =>
                     x.Status == OffboardingObligationStatus.Open && x.Kind == OffboardingObligationKind.TaskFollowUp &&
                     x.TaskId is Guid taskId && resolvedTaskIds.Contains(taskId)))
            obligation.Resolve(actor.UserId, now, "Task resolved before review.");
        item.ApproveReview(actor.UserId, now, input.Remarks);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, ct);
    }

    public async Task<OffboardingView> CancelAsync(Guid id, CancelInput input, CancellationToken ct)
    {
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        item.CheckVersion(input.RowVersion);
        item.Cancel(actor.UserId, clock.GetUtcNow().UtcDateTime, input.Reason);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, ct);
    }

    public async Task<OffboardingView> ChangeFinalPayAsync(Guid id, FinalPayInput input, CancellationToken ct)
    {
        if (!Enum.TryParse<FinalPayHandoffStatus>(input.Status?.Trim(), true, out var status))
            throw new ArgumentException("Select a valid final pay handoff status.");
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        item.CheckVersion(input.RowVersion);
        item.UpdateFinalPay(status, input.Reference, input.Notes, actor.UserId, clock.GetUtcNow().UtcDateTime);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, ct);
    }

    public async Task<OffboardingView> ChangeObligationAsync(Guid id, Guid obligationId, ObligationAction input,
        CancellationToken ct)
    {
        var action = input.Action?.Trim().ToLowerInvariant();
        if (action is not ("resolve" or "waive" or "reopen"))
            throw new ArgumentException("Select a valid obligation action.");
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        if (item.Status is OffboardingCaseState.Cancelled or OffboardingCaseState.Closed)
            throw new InvalidOperationException("Obligations for closed or cancelled offboarding cases cannot be changed.");
        var obligation = item.Obligations.SingleOrDefault(x => x.Id == obligationId) ?? throw new KeyNotFoundException();
        obligation.CheckVersion(input.RowVersion);
        var now = clock.GetUtcNow().UtcDateTime;
        switch (action)
        {
            case "resolve":
                obligation.Resolve(actor.UserId, now, input.Remarks);
                break;
            case "waive":
                obligation.Waive(actor.UserId, now, input.Remarks);
                break;
            default:
                obligation.Reopen(actor.UserId, now, input.Remarks);
                break;
        }
        var note = input.Remarks?.Trim();
        var historyRemarks = string.IsNullOrEmpty(note) ? obligation.Description : $"{obligation.Description}: {note}";
        if (historyRemarks.Length > 2000) historyRemarks = historyRemarks[..2000];
        item.RecordHistory($"obligation-{action}", null, actor.UserId, now, historyRemarks);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, ct);
    }

    public async Task<OffboardingView> CloseAsync(Guid id, ClosureInput input, CancellationToken ct)
    {
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        item.CheckVersion(input.RowVersion);
        if (item.Status != OffboardingCaseState.Executed)
            throw new InvalidOperationException("Only executed offboarding cases can be closed.");
        if (item.Obligations.Any(x => x.Status == OffboardingObligationStatus.Open))
            throw new InvalidOperationException("Resolve or waive all open obligations before closure.");
        item.Close(actor.UserId, clock.GetUtcNow().UtcDateTime, input.Remarks);
        await cases.SaveAsync(ct);
        return await DetailViewAsync(item, ct);
    }

    public async Task<OffboardingView[]> DueAsync(CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Read, false).CompanyId;
        var roster = (await directory.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        var today = await directory.TodayAsync(company, ct);
        var departments = (await templateDirectory.DepartmentsAsync(company, ct)).ToDictionary(x => x.Id, x => x.Name);
        var confidential = access.Has(OffboardingPermissions.Confidential, false);
        var items = await cases.DueForExecutionAsync(company, today, ct);
        return items.Select(item => View(item, roster, false, false, today, ClearanceReadiness.Empty, departments,
            confidential, false)).ToArray();
    }

    public async Task<OffboardingOverview> OverviewAsync(CancellationToken ct)
    {
        var company = access.Require(OffboardingPermissions.Read, false).CompanyId;
        var today = await directory.TodayAsync(company, ct);
        var roster = (await directory.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        var reasons = (await directory.ReasonsAsync(company, ct)).ToDictionary(x => x.Id, x => x.Name);
        var departmentNames = (await templateDirectory.DepartmentsAsync(company, ct)).ToDictionary(x => x.Id, x => x.Name);
        var records = await cases.ListAsync(company, null, true, ct);
        var separationRequests = await requests.ListAsync(company, null, ct);
        var active = records.Where(x => x.Status is OffboardingCaseState.Open or OffboardingCaseState.PendingExecution).ToArray();
        var openCases = active.Where(x => x.Status == OffboardingCaseState.Open).ToArray();
        var pendingTasks = openCases.SelectMany(x => x.Tasks)
            .Where(x => x.Status is ClearanceTaskStatus.Pending or ClearanceTaskStatus.InProgress).ToArray();
        var completed = records.Where(x => x.Status is OffboardingCaseState.Executed or OffboardingCaseState.Closed).ToArray();
        var monthStart = new DateOnly(today.Year, today.Month, 1).AddMonths(-11);
        var windowEnd = today.AddDays(30);
        var upcoming = records.Where(x => (x.Status is OffboardingCaseState.Open or OffboardingCaseState.PendingExecution) &&
                x.EffectiveDate >= today && x.EffectiveDate <= windowEnd)
            .Select(x => new OffboardingOverviewItem("Case", x.Id,
                roster.GetValueOrDefault(x.EmployeeId)?.Name ?? "Employee", x.EffectiveDate, x.Status.ToString(),
                x.Tasks.Count(task => task.Status is ClearanceTaskStatus.Pending or ClearanceTaskStatus.InProgress)))
            .ToList();
        var linkedRequests = records.Where(x => x.Source == SeparationSource.Request && x.SourceId.HasValue)
            .Select(x => x.SourceId!.Value).ToHashSet();
        upcoming.AddRange(separationRequests.Where(x => x.Current && x.DulyAuthorized && !linkedRequests.Contains(x.Id) &&
                x.EffectiveDate >= today && x.EffectiveDate <= windowEnd)
            .Select(x => new OffboardingOverviewItem("Request", x.Id,
                roster.GetValueOrDefault(x.EmployeeId)?.Name ?? "Employee", x.EffectiveDate, x.Status.ToString(), 0)));
        var completedInPeriod = completed.Where(x => x.EffectiveDate >= monthStart && x.EffectiveDate <= today).ToArray();
        var byType = completedInPeriod.GroupBy(x => reasons.GetValueOrDefault(x.ReasonId, "Unavailable separation type"))
            .Select(x => new OffboardingCount(x.Key, x.Count())).OrderByDescending(x => x.Count).ThenBy(x => x.Label).ToArray();
        var byDepartment = completedInPeriod.GroupBy(x =>
            departmentNames.GetValueOrDefault(roster.GetValueOrDefault(x.EmployeeId)?.DepartmentId ?? Guid.Empty,
                "Unavailable department"))
            .Select(x => new OffboardingCount(x.Key, x.Count())).OrderByDescending(x => x.Count).ThenBy(x => x.Label).ToArray();
        var byMonth = Enumerable.Range(0, 12).Select(offset => monthStart.AddMonths(offset))
            .Select(month => new OffboardingCount(month.ToString("yyyy-MM"),
                completedInPeriod.Count(x => x.EffectiveDate.Year == month.Year && x.EffectiveDate.Month == month.Month)))
            .ToArray();
        return new(separationRequests.Count(x => x.Current && x.Pending), upcoming.Count, active.Length, pendingTasks.Length,
            pendingTasks.Count(x => x.DueDate < today), completed.Length, completed.Length,
            records.Sum(x => x.Obligations.Count(obligation => obligation.Status == OffboardingObligationStatus.Open)),
            upcoming.OrderBy(x => x.EffectiveDate).ThenBy(x => x.EmployeeName).Take(20).ToArray(),
            byType, byDepartment, byMonth);
    }

    public async Task<OffboardingView> ExecuteAsync(Guid id, ExecutionInput input, CancellationToken ct)
    {
        var actor = access.Require(OffboardingPermissions.Manage, true);
        var item = await cases.FindAsync(actor.CompanyId, id, true, ct) ?? throw new KeyNotFoundException();
        if (item.Status == OffboardingCaseState.Executed)
            return await DetailViewAsync(item, ct);
        if (item.Status != OffboardingCaseState.PendingExecution)
            throw new InvalidOperationException("Only offboarding pending execution can be executed.");
        if (input.RowVersion is null || !item.RowVersion.SequenceEqual(input.RowVersion))
            throw new InvalidOperationException("Offboarding changed. Reload and retry.");
        var today = await directory.TodayAsync(actor.CompanyId, ct);
        if (item.EffectiveDate > today)
            throw new InvalidOperationException("The separation effective date has not been reached.");
        item.BeginExecution(actor.UserId, clock.GetUtcNow().UtcDateTime);
        await cases.SaveAsync(ct);
        var reference = item.ExecutionReference!;
        try
        {
            if (!item.ContractsCompletedAtUtc.HasValue)
            {
                var drafts = await gateway.ReconcileContractsAsync(item, reference, ct);
                AddObligations(item, drafts, actor.UserId, clock.GetUtcNow().UtcDateTime);
                item.CompleteExecutionStep(OffboardingObligationKind.Contract, actor.UserId, clock.GetUtcNow().UtcDateTime);
                await cases.SaveAsync(ct);
            }
            if (!item.LeaveCompletedAtUtc.HasValue)
            {
                var drafts = await gateway.ReconcileLeaveAsync(item, reference, ct);
                AddObligations(item, drafts, actor.UserId, clock.GetUtcNow().UtcDateTime);
                item.CompleteExecutionStep(OffboardingObligationKind.Leave, actor.UserId, clock.GetUtcNow().UtcDateTime);
                await cases.SaveAsync(ct);
            }
            if (!item.SchedulingCompletedAtUtc.HasValue)
            {
                var drafts = await gateway.ReconcileSchedulingAsync(item, reference, ct);
                AddObligations(item, drafts, actor.UserId, clock.GetUtcNow().UtcDateTime);
                item.CompleteExecutionStep(OffboardingObligationKind.Scheduling, actor.UserId, clock.GetUtcNow().UtcDateTime);
                await cases.SaveAsync(ct);
            }
            if (!item.SeparationCompletedAtUtc.HasValue)
            {
                await gateway.SeparateAsync(item, reference, ct);
                item.CompleteSeparationStep(actor.UserId, clock.GetUtcNow().UtcDateTime);
                await cases.SaveAsync(ct);
            }
            if (!item.AccessCompletedAtUtc.HasValue)
            {
                await gateway.RevokeAccessAsync(item, reference, ct);
                item.CompleteAccessStep(actor.UserId, clock.GetUtcNow().UtcDateTime);
                await cases.SaveAsync(ct);
            }
            item.MarkExecuted(actor.UserId, clock.GetUtcNow().UtcDateTime);
            await cases.SaveAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            item.RecordExecutionFailure(ex.Message, actor.UserId, clock.GetUtcNow().UtcDateTime);
            try { await cases.SaveAsync(CancellationToken.None); } catch { /* Preserve the original failure. */ }
            throw;
        }
        return await DetailViewAsync(item, ct);
    }

    private void AddObligations(OffboardingCase item, IEnumerable<OffboardingObligationDraft> drafts, Guid userId, DateTime now)
    {
        foreach (var draft in drafts)
        {
            if (string.IsNullOrWhiteSpace(draft.ReferenceKey) || string.IsNullOrWhiteSpace(draft.Description)) continue;
            var key = draft.ReferenceKey.Trim();
            if (item.Obligations.Any(x => x.Kind == draft.Kind && x.ReferenceKey == key)) continue;
            var created = item.AddObligation(draft.Kind, key, draft.Description, draft.TaskId, userId, now);
            cases.AddObligation(created);
        }
    }

    private async Task<(Guid Reason, DateOnly Last, DateOnly Effective, string Basis)> ResolveSourceAsync(StartOffboarding input,
        Guid company, CancellationToken ct)
    {
        if (input.Source == SeparationSource.Request && input.SourceId is Guid requestId)
        {
            var request = await requests.FindAsync(company, requestId, false, ct);
            if (request is null || !request.DulyAuthorized || request.EmployeeId != input.EmployeeId)
                throw new ArgumentException("Select a duly authorized request for this employment.");
            return (request.ReasonId, request.LastWorkingDay, request.EffectiveDate, "Authority recorded on the separation request.");
        }
        if ((await requests.ListAsync(company, input.EmployeeId, ct)).Any(x => x.Current))
            throw new InvalidOperationException("Use or resolve the existing separation request before manual initialization.");
        if (input.Source != SeparationSource.Manual &&
            !(await sources.DiscoverAsync(company, ct)).Any(x => x.EmployeeId == input.EmployeeId && x.Id == input.SourceId && x.Kind == input.Source))
            throw new ArgumentException("Select an authorized source for this employment.");
        return (input.ReasonId, input.LastWorkingDay, input.EffectiveDate,
            input.Authorization ?? throw new ArgumentException("Document the independent separation authority."));
    }

    private static OffboardingTemplate[] Applicable(IEnumerable<OffboardingTemplate> items, OffboardingEmployment e, Guid reason) =>
        items.Where(x => x.IsActive && (!x.SeparationReasonId.HasValue || x.SeparationReasonId == reason) &&
            (!x.DepartmentId.HasValue || x.DepartmentId == e.DepartmentId) && (!x.PositionId.HasValue || x.PositionId == e.PositionId))
            .OrderByDescending(Priority).ThenBy(x => x.Name).ToArray();

    private static int Priority(OffboardingTemplate template) =>
        (template.DepartmentId.HasValue ? 2 : 0) + (template.PositionId.HasValue ? 2 : 0) +
        (template.SeparationReasonId.HasValue ? 2 : 0) + (template.IsDefault ? 1 : 0);

    private static bool UniqueTop(OffboardingTemplate[] matches) =>
        matches.Length > 0 && (matches.Length == 1 || Priority(matches[0]) > Priority(matches[1]));

    private async Task<OffboardingView> DetailViewAsync(OffboardingCase item, CancellationToken ct, bool self = false) =>
        await DetailViewAsync(item, (await directory.EmployeesAsync(item.CompanyId, ct)).ToDictionary(x => x.Id), ct, self);

    private async Task<OffboardingView> DetailViewAsync(OffboardingCase item,
        IReadOnlyDictionary<Guid, OffboardingEmployment> roster, CancellationToken ct, bool self = false)
    {
        var today = await directory.TodayAsync(item.CompanyId, ct);
        var departments = (await templateDirectory.DepartmentsAsync(item.CompanyId, ct)).ToDictionary(x => x.Id, x => x.Name);
        var source = await readiness.CheckAsync(item, ct);
        var openOnboarding = !self && await sources.HasOpenOnboardingAsync(item.CompanyId, item.EmployeeId, ct);
        var confidential = !self && access.Has(OffboardingPermissions.Confidential, false);
        return View(item, roster, true, openOnboarding, today, source, departments, confidential, self);
    }

    private static OffboardingView View(OffboardingCase item, IReadOnlyDictionary<Guid, OffboardingEmployment> roster,
        bool detail, bool openOnboarding, DateOnly today, ClearanceReadiness source,
        IReadOnlyDictionary<Guid, string> departments, bool confidential, bool self)
    {
        var visibleTasks = self ? item.Tasks.Where(x => x.AssigneeId == item.EmployeeId) : item.Tasks;
        var rows = visibleTasks.OrderBy(x => x.Order).Select(x =>
        {
            var sourceReady = item.Status == OffboardingCaseState.Open && x.Status != ClearanceTaskStatus.Waived &&
                x.RequiresSource && source.Meets(x);
            var effective = x.Status == ClearanceTaskStatus.Completed && x.RequiresSource &&
                item.Status == OffboardingCaseState.Open && !sourceReady ? ClearanceTaskStatus.Pending : x.Status;
            var pending = item.Status == OffboardingCaseState.Open &&
                effective is ClearanceTaskStatus.Pending or ClearanceTaskStatus.InProgress;
            return (Task: x, Status: effective, SourceReady: sourceReady, Overdue: pending && x.DueDate < today);
        }).ToArray();
        var tasks = rows.Select(row => new ClearanceView(row.Task.Id, row.Task.Order, row.Task.Name, row.Task.Instructions,
            row.Task.Responsibility.ToString(), row.Task.AssigneeId, roster.GetValueOrDefault(row.Task.AssigneeId)?.Name,
            row.Task.ResponsibleDepartmentId,
            row.Task.ResponsibleDepartmentId is Guid department && departments.TryGetValue(department, out var departmentName)
                ? departmentName : null,
            row.Task.DueDate, row.Task.Mandatory, row.Task.Verification.ToString(), row.Task.Category.ToString(),
            row.Status.ToString(), row.Task.RequiresSource, row.SourceReady, row.Overdue, row.Task.ResolvedByUserId,
            row.Task.ResolvedAtUtc, row.Task.Remarks)).ToArray();
        var visibleIds = visibleTasks.Select(x => x.Id).ToHashSet();
        var history = detail ? item.History
            .Where(x => !self || x.TaskId is Guid taskId && visibleIds.Contains(taskId))
            .OrderByDescending(x => x.AtUtc).ThenBy(x => x.Id)
            .Select(x => new ClearanceHistoryView(x.TaskId, x.Action, x.ActorUserId, x.AtUtc, x.Remarks)).ToArray() : [];
        var interview = detail && item.ExitInterview is not null
            ? ExitInterviewView.From(item.ExitInterview, confidential, self) : null;
        var obligations = !self && detail
            ? item.Obligations.OrderBy(x => x.InitiatedAtUtc).ThenBy(x => x.Id).Select(x => new ObligationView(
                x.Id, x.Kind.ToString(), x.ReferenceKey, x.TaskId, x.Description, x.Status.ToString(),
                x.InitiatedByUserId, x.InitiatedAtUtc, x.ResolvedByUserId, x.ResolvedAtUtc, x.ResolutionRemarks,
                x.RowVersion)).ToArray()
            : [];
        var openObligations = self ? 0 : item.Obligations.Count(x => x.Status == OffboardingObligationStatus.Open);
        var finalPay = self
            ? new FinalPayHandoffView("Pending", null, null, null, null, false)
            : new FinalPayHandoffView(item.FinalPayStatus.ToString(), item.FinalPayReference, item.FinalPayNotes,
                item.FinalPayUpdatedByUserId, item.FinalPayUpdatedAtUtc, item.IsFinalPayReady);
        var canClose = item.Status == OffboardingCaseState.Executed && openObligations == 0 && item.IsFinalPayReady;
        return new(item.Id, item.EmployeeId, roster.GetValueOrDefault(item.EmployeeId)?.Name, item.ReasonId,
            roster.GetValueOrDefault(item.EmployeeId)?.DepartmentId, roster.GetValueOrDefault(item.CoordinatorId)?.Name,
            item.LastWorkingDay, item.EffectiveDate, item.TargetDate, item.Source.ToString(), detail ? item.SourceId : null,
            item.Status.ToString(), item.TemplateName, item.TemplateRevision, openOnboarding, item.RowVersion,
            detail ? tasks : [],
            history,
            tasks.Length, rows.Count(x => x.Status == ClearanceTaskStatus.Completed),
            rows.Count(x => x.Status == ClearanceTaskStatus.Waived), rows.Count(x => x.Overdue), interview,
            item.ReviewedByUserId, item.ReviewedAtUtc, self ? null : item.ReviewRemarks,
            item.ExecutionReference, item.ExecutedByUserId, item.ExecutedAtUtc, item.ExecutionStartedAtUtc,
            item.ExecutionAttempts, item.ExecutionLastError,
            item.Status == OffboardingCaseState.PendingExecution && item.EffectiveDate <= today,
            item.ContractsCompletedAtUtc.HasValue, item.LeaveCompletedAtUtc.HasValue,
            item.SchedulingCompletedAtUtc.HasValue, item.SeparationCompletedAtUtc.HasValue,
            item.AccessCompletedAtUtc.HasValue,
            item.ClosedByUserId, item.ClosedAtUtc, self ? null : item.ClosureRemarks,
            item.CancelledAtUtc, self ? null : item.CancelReason,
            finalPay, obligations, openObligations, canClose);
    }
}
