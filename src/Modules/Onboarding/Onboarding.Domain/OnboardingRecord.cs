namespace Onboarding.Domain;

public enum OnboardingStatus { NotStarted = 1, InProgress, Completed, Cancelled }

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
    public List<OnboardingTask> Tasks { get; private set; } = [];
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
}
