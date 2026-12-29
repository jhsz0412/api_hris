namespace Offboarding.Domain;

public enum SeparationSource { Manual = 1, Request, Contract, DisciplinaryAction }
public enum OffboardingCaseState { Open = 1, Closed, Cancelled }
public enum ClearanceTaskStatus { Pending = 1, InProgress, Completed, Waived }

public sealed record ClearanceHistory(Guid Id, Guid CompanyId, Guid CaseId, Guid? TaskId,
    string Action, Guid ActorUserId, DateTime AtUtc, string? Remarks);

public sealed class OffboardingCase
{
    private OffboardingCase() { }

    public OffboardingCase(Guid company, Guid employee, Guid reason, DateOnly lastDay, DateOnly effective,
        DateOnly target, Guid coordinator, Guid? supervisor, SeparationSource source, Guid? sourceId,
        Guid actor, string authority, DateTime now, OffboardingTemplate template)
    {
        if (company != template.CompanyId || !template.IsActive || effective < lastDay ||
            target < lastDay || (source == SeparationSource.Manual) == sourceId.HasValue)
            throw new ArgumentException("Check the source, template, and separation dates.");
        CompanyId = company;
        EmployeeId = employee;
        ReasonId = reason;
        LastWorkingDay = lastDay;
        EffectiveDate = effective;
        TargetDate = target;
        CoordinatorId = coordinator;
        Source = source;
        SourceId = sourceId;
        AuthorizedBy = actor;
        Authorization = OffboardingTemplate.Required(authority, 2000);
        AuthorizedAtUtc = now;
        TemplateId = template.Id;
        TemplateName = template.Name;
        TemplateRevision = template.Revision;
        Tasks = template.Checklist().Select((definition, index) => new ClearanceTask(this, definition, index + 1,
            definition.Responsibility switch
            {
                TaskResponsibility.Employee => employee,
                TaskResponsibility.Supervisor => supervisor ?? throw new ArgumentException("This template requires a current supervisor."),
                TaskResponsibility.NamedEmployee => definition.EmployeeId!.Value,
                _ => coordinator
            })).ToList();
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid ReasonId { get; private set; }
    public DateOnly LastWorkingDay { get; private set; }
    public DateOnly EffectiveDate { get; private set; }
    public DateOnly TargetDate { get; private set; }
    public Guid CoordinatorId { get; private set; }
    public SeparationSource Source { get; private set; }
    public Guid? SourceId { get; private set; }
    public Guid AuthorizedBy { get; private set; }
    public DateTime AuthorizedAtUtc { get; private set; }
    public string Authorization { get; private set; } = "";
    public Guid TemplateId { get; private set; }
    public string TemplateName { get; private set; } = "";
    public int TemplateRevision { get; private set; }
    public OffboardingCaseState Status { get; private set; } = OffboardingCaseState.Open;
    public int ChangeSequence { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<ClearanceTask> Tasks { get; private set; } = [];
    public List<ClearanceHistory> History { get; private set; } = [];
    public ExitInterview? ExitInterview { get; private set; }

    public void CheckVersion(byte[]? version)
    {
        if (version is null || !RowVersion.SequenceEqual(version))
            throw new InvalidOperationException("Offboarding changed. Reload and retry.");
    }

    public void RequireEditable(byte[]? version)
    {
        CheckVersion(version);
        if (Status != OffboardingCaseState.Open)
            throw new InvalidOperationException("This offboarding case is not open.");
    }

    public void RecordTaskChange(ClearanceTask task, string action, Guid user, DateTime now, string? remarks)
    {
        if (Status != OffboardingCaseState.Open || task.CaseId != Id)
            throw new InvalidOperationException("Task cannot be changed.");
        ChangeSequence++;
        History.Add(new(Guid.NewGuid(), CompanyId, Id, task.Id,
            OffboardingTemplate.Required(action, 40), user, now, OffboardingTemplate.Optional(remarks, 2000)));
    }

    public ExitInterview NewExitInterview()
    {
        if (Status == OffboardingCaseState.Cancelled)
            throw new InvalidOperationException("A cancelled offboarding case cannot record an exit interview.");
        if (ExitInterview is not null)
            throw new InvalidOperationException("This offboarding case already has an exit interview.");
        return new ExitInterview(CompanyId, Id);
    }

    public void AttachExitInterview(ExitInterview item)
    {
        if (item.CompanyId != CompanyId || item.CaseId != Id)
            throw new ArgumentException("Exit interview does not belong to this case.");
        ExitInterview = item;
    }
}

public sealed class ClearanceTask
{
    private ClearanceTask() { }
    internal ClearanceTask(OffboardingCase item, ChecklistItem definition, int order, Guid assignee)
    {
        CompanyId = item.CompanyId;
        CaseId = item.Id;
        Order = order;
        Name = definition.Name;
        Instructions = definition.Instructions;
        Responsibility = definition.Responsibility;
        AssigneeId = assignee;
        ResponsibleDepartmentId = definition.ResponsibleDepartmentId;
        Category = definition.Category;
        DueDate = item.EffectiveDate.AddDays(definition.DueOffset);
        Mandatory = definition.Mandatory;
        Verification = definition.Verification;
        DocumentTypeId = definition.DocumentTypeId;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid CaseId { get; private set; }
    public int Order { get; private set; }
    public string Name { get; private set; } = "";
    public string? Instructions { get; private set; }
    public TaskResponsibility Responsibility { get; private set; }
    public Guid AssigneeId { get; private set; }
    public Guid? ResponsibleDepartmentId { get; private set; }
    public ClearanceCategory Category { get; private set; }
    public DateOnly DueDate { get; private set; }
    public bool Mandatory { get; private set; }
    public TaskVerification Verification { get; private set; }
    public Guid? DocumentTypeId { get; private set; }
    public ClearanceTaskStatus Status { get; private set; } = ClearanceTaskStatus.Pending;
    public Guid? ResolvedByUserId { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public string? Remarks { get; private set; }
    public bool RequiresSource => Verification is TaskVerification.ContractClosed or TaskVerification.DocumentRequirement or
        TaskVerification.AccountReview or TaskVerification.LeaveReview or TaskVerification.SchedulingReview;
    public bool HasValidWaiver => Status == ClearanceTaskStatus.Waived &&
        ResolvedByUserId.HasValue && ResolvedAtUtc.HasValue && !string.IsNullOrWhiteSpace(Remarks);

    private void RequireOpen()
    {
        if (Status is ClearanceTaskStatus.Completed or ClearanceTaskStatus.Waived)
            throw new InvalidOperationException("This task is already resolved.");
    }

    public void Reassign(Guid employeeId, Guid? departmentId)
    {
        RequireOpen();
        if (Verification == TaskVerification.Acknowledgment)
            throw new InvalidOperationException("Acknowledgments must stay assigned to the offboarded employee.");
        if (employeeId == Guid.Empty || departmentId == Guid.Empty)
            throw new ArgumentException("Select a valid responsible person and department.");
        AssigneeId = employeeId;
        ResponsibleDepartmentId = departmentId;
    }

    public void Start()
    {
        RequireOpen();
        if (Status != ClearanceTaskStatus.Pending) throw new InvalidOperationException("This task is already in progress.");
        Status = ClearanceTaskStatus.InProgress;
    }

    public void Complete(Guid user, DateTime now, string? remarks, bool ready)
    {
        RequireOpen();
        if (RequiresSource && !ready) throw new InvalidOperationException("The source requirement is not ready.");
        Resolve(ClearanceTaskStatus.Completed, user, now, OffboardingTemplate.Optional(remarks, 2000));
    }

    public void Waive(Guid user, DateTime now, string? reason, bool sourceNoLongerReady = false)
    {
        if (!(sourceNoLongerReady && RequiresSource && Status == ClearanceTaskStatus.Completed)) RequireOpen();
        Resolve(ClearanceTaskStatus.Waived, user, now, OffboardingTemplate.Required(reason, 2000));
    }

    public void Reopen()
    {
        if (Status is ClearanceTaskStatus.Pending or ClearanceTaskStatus.InProgress)
            throw new InvalidOperationException("Only completed or waived tasks can be reopened.");
        Status = ClearanceTaskStatus.Pending;
        ResolvedByUserId = null;
        ResolvedAtUtc = null;
        Remarks = null;
    }

    private void Resolve(ClearanceTaskStatus status, Guid user, DateTime now, string? remarks)
    {
        Status = status;
        ResolvedByUserId = user;
        ResolvedAtUtc = now;
        Remarks = remarks;
    }
}
