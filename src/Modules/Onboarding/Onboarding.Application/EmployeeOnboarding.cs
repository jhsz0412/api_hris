using Onboarding.Domain;

namespace Onboarding.Application;

public sealed record OnboardingEmployment(Guid Id, string Name, Guid DepartmentId, Guid PositionId,
    Guid? SupervisorId, DateOnly StartDate, bool Eligible);
public sealed record HiringSource(Guid OfferId, Guid EmployeeId, string Reference);
public interface IOnboardingSources
{
    Task<OnboardingEmployment[]> EmployeesAsync(Guid companyId, CancellationToken ct);
    Task<HiringSource[]> HiresAsync(Guid companyId, CancellationToken ct);
    Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct);
}

public interface IOnboardingRepository
{
    Task<OnboardingRecord[]> ListAsync(Guid companyId, CancellationToken ct, bool includeTasks = false, Guid? employeeId = null);
    Task<OnboardingRecord[]> ForEmploymentAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    Task<OnboardingRecord?> FindAsync(Guid companyId, Guid id, bool track, CancellationToken ct);
    void Add(OnboardingRecord record);
    Task SaveAsync(CancellationToken ct);
}

public sealed record InitializeOnboarding(Guid EmployeeId, Guid? OfferId, Guid? TemplateId, Guid CoordinatorId, DateOnly TargetDate);
public sealed record TaskView(Guid Id, int Order, string Name, string? Instructions, string Responsibility, Guid AssignedEmployeeId,
    string? AssigneeName, DateOnly DueDate, bool Mandatory, string Verification, string Status,
    bool SourceReady, bool Overdue, bool DueSoon, Guid? ResolvedByUserId, DateTime? ResolvedAtUtc, string? Remarks);
public sealed record RecordView(Guid Id, Guid EmployeeId, string? EmployeeName, string? CoordinatorName, Guid? OfferId,
    DateOnly StartDate, DateOnly TargetDate, string TemplateName, int TemplateRevision, string Status, byte[] RowVersion,
    TaskView[] Tasks, TaskHistoryView[] History, int TotalTasks, int CompletedTasks, int WaivedTasks,
    DateTime? CompletedAtUtc, Guid? CompletedByUserId, int OverdueTasks);
public sealed record HireOption(OnboardingEmployment Employee, Guid OfferId, string Reference);
public sealed record InitializationOptions(HireOption[] Hires, OnboardingEmployment[] Employees, DateOnly Today);
public sealed record ApplicableTemplate(Guid Id, string Name, int Revision, bool Suggested);

public sealed partial class EmployeeOnboardingService(IOnboardingRepository records, ITemplateRepository templates,
    IOnboardingAccess access, IOnboardingSources sources, IOnboardingReadiness readiness, TimeProvider clock)
{
    public async Task<RecordView[]> ListAsync(Guid? employeeId, CancellationToken ct)
    {
        var company = access.Require(OnboardingPermissions.Read, false).CompanyId;
        var roster = (await sources.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        var today = await sources.TodayAsync(company, ct);
        var list = await records.ListAsync(company, ct, includeTasks: true, employeeId);
        var views = new List<RecordView>(list.Length);
        foreach (var record in list)
            views.Add(View(record, roster, false, today, await CheckReadinessAsync(record, ct)));
        return views.ToArray();
    }

    public async Task<RecordView> DetailAsync(Guid id, CancellationToken ct)
    {
        var company = access.Require(OnboardingPermissions.Read, false).CompanyId;
        var record = await records.FindAsync(company, id, false, ct) ?? throw new KeyNotFoundException();
        return await DetailViewAsync(record, (await sources.EmployeesAsync(company, ct)).ToDictionary(x => x.Id), false, ct);
    }

    public Task<InitializationOptions> OptionsAsync(CancellationToken ct) =>
        OptionsAsync(access.Require(OnboardingPermissions.Manage, false).CompanyId, ct);

    private async Task<InitializationOptions> OptionsAsync(Guid company, CancellationToken ct)
    {
        var roster = (await sources.EmployeesAsync(company, ct)).Where(x => x.Eligible).ToDictionary(x => x.Id);
        var existing = await records.ListAsync(company, ct);
        var active = existing.Where(x => x.Status is OnboardingStatus.NotStarted or OnboardingStatus.InProgress)
            .Select(x => x.EmployeeId).ToHashSet();
        var handledOffers = existing.Select(x => x.OfferId).ToHashSet();
        var hires = (await sources.HiresAsync(company, ct))
            .Where(x => !handledOffers.Contains(x.OfferId) && !active.Contains(x.EmployeeId) && roster.ContainsKey(x.EmployeeId))
            .Select(x => new HireOption(roster[x.EmployeeId], x.OfferId, x.Reference)).ToArray();
        return new(hires, roster.Values.ToArray(), await sources.TodayAsync(company, ct));
    }

    public async Task<ApplicableTemplate[]> ApplicableAsync(Guid employeeId, CancellationToken ct)
    {
        var company = access.Require(OnboardingPermissions.Manage, false).CompanyId;
        var employee = (await sources.EmployeesAsync(company, ct)).SingleOrDefault(x => x.Id == employeeId && x.Eligible)
            ?? throw new KeyNotFoundException();
        var matches = Applicable(await templates.ListAsync(company, ct), employee);
        return matches.Select((template, index) => new ApplicableTemplate(template.Id, template.Name, template.Revision,
            index == 0 && (matches.Length == 1 || Priority(template) > Priority(matches[1])))).ToArray();
    }

    public async Task<RecordView> InitializeAsync(InitializeOnboarding input, CancellationToken ct)
    {
        var company = access.Require(OnboardingPermissions.Manage, true).CompanyId;
        var roster = (await sources.EmployeesAsync(company, ct)).ToDictionary(x => x.Id);
        if (!roster.TryGetValue(input.EmployeeId, out var employee) || !employee.Eligible ||
            !roster.TryGetValue(input.CoordinatorId, out var coordinator) || !coordinator.Eligible)
            throw new ArgumentException("Select an eligible employee and coordinator from this company.");
        var hires = await sources.HiresAsync(company, ct);
        if (input.OfferId.HasValue && !hires.Any(x => x.OfferId == input.OfferId && x.EmployeeId == employee.Id))
            throw new ArgumentException("Select a completed Recruitment hire for this employment.");
        var existing = await records.ListAsync(company, ct);
        if (!input.OfferId.HasValue && hires.Any(x => x.EmployeeId == employee.Id &&
            !existing.Any(record => record.OfferId == x.OfferId)))
            throw new ArgumentException("Initialize this employee from the completed Recruitment hire.");
        if (existing.Any(x => x.EmployeeId == employee.Id &&
            (x.Status is OnboardingStatus.NotStarted or OnboardingStatus.InProgress ||
             (input.OfferId.HasValue ? x.OfferId == input.OfferId : x.OfferId == null && x.StartDate == employee.StartDate))))
            throw new InvalidOperationException("Onboarding already exists for this employment or hiring event.");

        var matches = Applicable(await templates.ListAsync(company, ct), employee);
        var template = input.TemplateId.HasValue ? matches.SingleOrDefault(x => x.Id == input.TemplateId)
            : matches.FirstOrDefault() is { } first && (matches.Length == 1 || Priority(first) > Priority(matches[1])) ? first : null;
        if (template is null) throw new ArgumentException("Select an applicable template. If choices are tied, choose one explicitly.");
        var record = new OnboardingRecord(company, employee.Id, input.OfferId, coordinator.Id,
            employee.StartDate, input.TargetDate, template, employee.SupervisorId);
        if (record.Tasks.Any(x => !roster.TryGetValue(x.AssignedEmployeeId, out var assignee) || !assignee.Eligible))
            throw new ArgumentException("The template has an unavailable assignee. Update the template or employee assignment.");
        records.Add(record);
        await records.SaveAsync(ct);
        return await DetailViewAsync(record, roster, false, ct);
    }

    private static OnboardingTemplate[] Applicable(IEnumerable<OnboardingTemplate> templates, OnboardingEmployment employee) =>
        templates.Where(x => x.IsActive && (!x.DepartmentId.HasValue || x.DepartmentId == employee.DepartmentId) &&
            (!x.PositionId.HasValue || x.PositionId == employee.PositionId))
            .OrderByDescending(Priority).ThenBy(x => x.Name).ThenBy(x => x.Id).ToArray();

    private static int Priority(OnboardingTemplate template) =>
        template.DepartmentId.HasValue && template.PositionId.HasValue ? 3 :
        template.DepartmentId.HasValue || template.PositionId.HasValue ? 2 : template.IsDefault ? 1 : 0;

    private static RecordView View(OnboardingRecord record, IReadOnlyDictionary<Guid, OnboardingEmployment> roster, bool detail,
        DateOnly today = default, SourceReadiness? source = null, bool self = false)
    {
        var tasks = record.Tasks.OrderBy(x => x.Order).Select(x =>
        {
            var sourceReady = record.Active && x.Status != OnboardingTaskStatus.Waived && source?.Meets(x) == true;
            var complete = x.Status != OnboardingTaskStatus.Waived &&
                (record.Active && x.RequiresSource ? sourceReady : x.Status == OnboardingTaskStatus.Completed);
            var pending = record.Active && !complete && x.Status != OnboardingTaskStatus.Waived;
            return new TaskView(x.Id, x.Order, x.Name, x.Instructions, x.Responsibility.ToString(), x.AssignedEmployeeId,
                roster.GetValueOrDefault(x.AssignedEmployeeId)?.Name, x.DueDate, x.Mandatory, x.Verification.ToString(),
                complete ? "Completed" : x.Status == OnboardingTaskStatus.Completed ? "Pending" : x.Status.ToString(),
                sourceReady, pending && x.DueDate < today, pending && x.DueDate >= today && x.DueDate.DayNumber - today.DayNumber <= 3,
                self ? null : x.ResolvedByUserId, x.ResolvedAtUtc, self && x.Status == OnboardingTaskStatus.Waived ? null : x.Remarks);
        }).ToArray();
        return new(record.Id, record.EmployeeId, roster.GetValueOrDefault(record.EmployeeId)?.Name,
            roster.GetValueOrDefault(record.CoordinatorId)?.Name, self ? null : record.OfferId, record.StartDate, record.TargetDate,
            record.TemplateName, record.TemplateRevision, record.Status.ToString(), record.RowVersion,
            detail ? tasks.Where(x => !self || x.AssignedEmployeeId == record.EmployeeId).ToArray() : [],
            detail && !self ? record.History.OrderByDescending(x => x.AtUtc).ThenBy(x => x.Id)
                .Select(x => new TaskHistoryView(x.TaskId, x.Action, x.ActorUserId, x.AtUtc, x.Remarks)).ToArray() : [],
            tasks.Length, tasks.Count(x => x.Status == "Completed"), tasks.Count(x => x.Status == "Waived"), record.CompletedAtUtc,
            self ? null : record.CompletedByUserId, tasks.Count(x => x.Overdue));
    }
}
