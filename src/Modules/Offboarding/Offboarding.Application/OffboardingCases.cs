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
    void Add(OffboardingCase item);
    void AddInterview(ExitInterview item);
    Task SaveAsync(CancellationToken ct);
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
public sealed record OffboardingView(Guid Id, Guid EmployeeId, string? EmployeeName, Guid ReasonId, Guid? DepartmentId, string? Coordinator,
    DateOnly LastWorkingDay, DateOnly EffectiveDate, DateOnly TargetDate, string Source, Guid? SourceId,
    string Status, string TemplateName, int TemplateRevision, bool OpenOnboarding, byte[] RowVersion, ClearanceView[] Tasks,
    ClearanceHistoryView[] History, int TotalTasks, int CompletedTasks, int WaivedTasks, int OverdueTasks,
    ExitInterviewView? ExitInterview);
public sealed record TaskAction(string Action, string? Remarks, Guid? AssignedEmployeeId, Guid? ResponsibleDepartmentId, byte[] RowVersion);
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
    TimeProvider clock)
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
        var linked = all.Where(x => x.SourceId.HasValue).Select(x => (x.Source, x.SourceId!.Value)).ToHashSet();
        var employees = await directory.EmployeesAsync(company, ct);
        var openEmployees = all.Where(x => x.Status == OffboardingCaseState.Open).Select(x => x.EmployeeId).ToHashSet();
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
        if (all.Any(x => x.Status == OffboardingCaseState.Open || input.SourceId.HasValue && x.Source == input.Source && x.SourceId == input.SourceId))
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
        return new(item.Id, item.EmployeeId, roster.GetValueOrDefault(item.EmployeeId)?.Name, item.ReasonId,
            roster.GetValueOrDefault(item.EmployeeId)?.DepartmentId, roster.GetValueOrDefault(item.CoordinatorId)?.Name,
            item.LastWorkingDay, item.EffectiveDate, item.TargetDate, item.Source.ToString(), detail ? item.SourceId : null,
            item.Status.ToString(), item.TemplateName, item.TemplateRevision, openOnboarding, item.RowVersion,
            detail ? tasks : [],
            history,
            tasks.Length, rows.Count(x => x.Status == ClearanceTaskStatus.Completed),
            rows.Count(x => x.Status == ClearanceTaskStatus.Waived), rows.Count(x => x.Overdue), interview);
    }
}
