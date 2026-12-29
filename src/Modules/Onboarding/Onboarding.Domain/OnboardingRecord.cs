namespace Onboarding.Domain;

public enum OnboardingStatus { NotStarted = 1, InProgress, Completed, Cancelled }

public enum OnboardingTaskStatus { Pending = 1, InProgress, Completed, Waived }

public sealed record OnboardingHistory(Guid Id, Guid CompanyId, Guid RecordId, Guid? TaskId,
    string Action, Guid ActorUserId, DateTime AtUtc, string? Remarks);

public sealed class OnboardingRecord
{
    private OnboardingRecord() { }

    public OnboardingRecord(Guid companyId, Guid employeeId, Guid? offerId, Guid coordinatorId,
        DateOnly start, DateOnly target, OnboardingTemplate template, Guid? supervisorId)
    {
        if (companyId != template.CompanyId || !template.IsActive || start == default || target < start)
            throw new ArgumentException("Select an active template and a target date on or after the employment start.");
        CompanyId = companyId;
        EmployeeId = employeeId;
        OfferId = offerId;
        CoordinatorId = coordinatorId;
        StartDate = start;
        TargetDate = target;
        TemplateId = template.Id;
        TemplateRevision = template.Revision;
        TemplateName = template.Name;
        Tasks = template.Checklist().Select((task, i) => new OnboardingTask(this, i + 1, task,
            task.Responsibility switch
            {
                TaskResponsibility.Employee => employeeId,
                TaskResponsibility.Supervisor => supervisorId ?? throw new ArgumentException("The selected template requires an assigned supervisor."),
                TaskResponsibility.NamedEmployee => task.EmployeeId!.Value,
                _ => coordinatorId
            })).ToList();
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid? OfferId { get; private set; }
    public Guid CoordinatorId { get; private set; }
    public Guid TemplateId { get; private set; }
    public int TemplateRevision { get; private set; }
    public string TemplateName { get; private set; } = "";
    public DateOnly StartDate { get; private set; }
    public DateOnly TargetDate { get; private set; }
    public OnboardingStatus Status { get; private set; } = OnboardingStatus.NotStarted;
    public bool Active => Status is OnboardingStatus.NotStarted or OnboardingStatus.InProgress;
    public int ChangeSequence { get; private set; }
    public Guid? CompletedByUserId { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public List<OnboardingHistory> History { get; private set; } = [];
    public List<OnboardingTask> Tasks { get; private set; } = [];

    public void RequireVersion(byte[]? rowVersion)
    {
        if (rowVersion is null || !RowVersion.SequenceEqual(rowVersion))
            throw new InvalidOperationException("Onboarding changed. Reload and try again.");
    }

    public void RequireEditable(byte[]? rowVersion)
    {
        RequireVersion(rowVersion);
        if (!Active) throw new InvalidOperationException("This onboarding record is closed.");
    }

    public void Complete(Func<OnboardingTask, bool> sourceReady, Guid actor, DateTime now, string? remarks)
    {
        if (!Active) throw new InvalidOperationException("Only an active onboarding can be completed.");
        var unresolved = Tasks.Where(task => task.Mandatory && !task.HasValidWaiver &&
            (task.RequiresSource ? !sourceReady(task) : task.Status != OnboardingTaskStatus.Completed))
            .Select(task => task.Name).ToArray();
        if (unresolved.Length > 0)
            throw new InvalidOperationException("Resolve required tasks before completing: " + string.Join(", ", unresolved.Take(5)));
        foreach (var task in Tasks.Where(x => x.RequiresSource && x.Status is OnboardingTaskStatus.Pending or OnboardingTaskStatus.InProgress && sourceReady(x)))
            task.Complete(actor, now, null, true);
        CompletedByUserId = actor;
        CompletedAtUtc = now;
        Transition(OnboardingStatus.Completed, "completed", actor, now, OnboardingTemplate.Optional(remarks, 2000));
    }

    public void Reopen(Guid actor, DateTime now, string? reason)
    {
        if (Active) throw new InvalidOperationException("Only a closed onboarding can be reopened.");
        Transition(OnboardingStatus.InProgress, "reopened", actor, now, OnboardingTemplate.Required(reason, 2000));
        CompletedByUserId = null;
        CompletedAtUtc = null;
    }

    public void Cancel(Guid actor, DateTime now, string? reason)
    {
        if (!Active) throw new InvalidOperationException("Only an active onboarding can be cancelled.");
        Transition(OnboardingStatus.Cancelled, "cancelled", actor, now, OnboardingTemplate.Required(reason, 2000));
    }

    private void Transition(OnboardingStatus status, string action, Guid actor, DateTime now, string? remarks)
    {
        Status = status;
        ChangeSequence++;
        History.Add(new(Guid.NewGuid(), CompanyId, Id, null, action, actor, now, remarks));
    }

    public void RecordTaskChange(OnboardingTask task, string action, Guid user, DateTime now, string? remarks)
    {
        if (!Active || task.RecordId != Id) throw new InvalidOperationException("Task cannot be changed.");
        ChangeSequence++;
        Status = OnboardingStatus.InProgress;
        History.Add(new(Guid.NewGuid(), CompanyId, Id, task.Id, action, user, now,
            OnboardingTemplate.Optional(remarks, 2000)));
    }
    public byte[] RowVersion { get; private set; } = [];
}

public sealed class OnboardingTask
{
    private OnboardingTask() { }
    internal OnboardingTask(OnboardingRecord record, int order, ChecklistItem item, Guid assigned)
    {
        CompanyId = record.CompanyId;
        RecordId = record.Id;
        Order = order;
        Name = item.Name;
        Instructions = item.Instructions;
        Responsibility = item.Responsibility;
        AssignedEmployeeId = assigned;
        Mandatory = item.Mandatory;
        Verification = item.Verification;
        DocumentTypeId = item.DocumentTypeId;
        DueDate = record.StartDate.AddDays(item.DueOffset);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid RecordId { get; private set; }
    public int Order { get; private set; }
    public string Name { get; private set; } = "";
    public string? Instructions { get; private set; }
    public TaskResponsibility Responsibility { get; private set; }
    public Guid AssignedEmployeeId { get; private set; }
    public DateOnly DueDate { get; private set; }
    public bool Mandatory { get; private set; }
    public TaskVerification Verification { get; private set; }
    public Guid? DocumentTypeId { get; private set; }
    public OnboardingTaskStatus Status { get; private set; } = OnboardingTaskStatus.Pending;
    public Guid? ResolvedByUserId { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public string? Remarks { get; private set; }
    public bool HasValidWaiver => Status == OnboardingTaskStatus.Waived &&
        ResolvedByUserId.HasValue && ResolvedAtUtc.HasValue && !string.IsNullOrWhiteSpace(Remarks);
    public bool RequiresSource => Verification is TaskVerification.Contract or TaskVerification.DocumentRequirement or TaskVerification.Account;

    private void RequireOpen()
    {
        if (Status is OnboardingTaskStatus.Completed or OnboardingTaskStatus.Waived)
            throw new InvalidOperationException("This task is already resolved.");
    }

    public void Reassign(Guid employeeId)
    {
        RequireOpen();
        if (Verification == TaskVerification.Acknowledgment)
            throw new InvalidOperationException("Acknowledgments must stay assigned to the onboarded employee.");
        AssignedEmployeeId = employeeId;
    }

    public void Start()
    {
        RequireOpen();
        if (Status != OnboardingTaskStatus.Pending) throw new InvalidOperationException("This task is already in progress.");
        Status = OnboardingTaskStatus.InProgress;
    }

    public void Complete(Guid user, DateTime now, string? remarks, bool ready)
    {
        RequireOpen();
        if (RequiresSource && !ready) throw new InvalidOperationException("The source requirement is not ready.");
        Resolve(OnboardingTaskStatus.Completed, user, now, OnboardingTemplate.Optional(remarks, 2000));
    }

    public void Waive(Guid user, DateTime now, string? reason, bool sourceNoLongerReady = false)
    {
        if (!(sourceNoLongerReady && RequiresSource && Status == OnboardingTaskStatus.Completed)) RequireOpen();
        Resolve(OnboardingTaskStatus.Waived, user, now, OnboardingTemplate.Required(reason, 2000));
    }

    private void Resolve(OnboardingTaskStatus status, Guid user, DateTime now, string? remarks)
    {
        Status = status;
        ResolvedByUserId = user;
        ResolvedAtUtc = now;
        Remarks = remarks;
    }
}
