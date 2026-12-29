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
    public List<OnboardingHistory> History { get; private set; } = [];
    public List<OnboardingTask> Tasks { get; private set; } = [];

    public void RequireEditable(byte[]? rowVersion)
    {
        if (rowVersion is null || !RowVersion.SequenceEqual(rowVersion))
            throw new InvalidOperationException("Onboarding changed. Reload and try again.");
        if (!Active) throw new InvalidOperationException("This onboarding record is closed.");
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

    public void Waive(Guid user, DateTime now, string? reason)
    {
        RequireOpen();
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
