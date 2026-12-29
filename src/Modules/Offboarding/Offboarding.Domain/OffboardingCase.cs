namespace Offboarding.Domain;

public enum SeparationSource { Manual = 1, Request, Contract, DisciplinaryAction }
public enum OffboardingCaseState { Open = 1, Closed, Cancelled }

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
    public byte[] RowVersion { get; private set; } = [];
    public List<ClearanceTask> Tasks { get; private set; } = [];

    public void CheckVersion(byte[]? version)
    {
        if (version is null || !RowVersion.SequenceEqual(version))
            throw new InvalidOperationException("Offboarding changed. Reload and retry.");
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
    public DateOnly DueDate { get; private set; }
    public bool Mandatory { get; private set; }
    public TaskVerification Verification { get; private set; }
    public Guid? DocumentTypeId { get; private set; }
}
