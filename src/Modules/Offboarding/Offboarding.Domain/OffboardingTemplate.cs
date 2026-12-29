using System.Text.Json;

namespace Offboarding.Domain;

public enum TaskResponsibility { Coordinator = 1, Employee, Supervisor, NamedEmployee }
public enum TaskVerification { Manual = 1, ContractClosed, DocumentRequirement, AccountReview, Acknowledgment, LeaveReview, SchedulingReview }
public enum ClearanceCategory
{
    Other = 0, HrDocumentation = 1, DepartmentTurnover = 2, ItEquipmentAndAccess = 3,
    AdministrationProperty = 4, FinanceObligations = 5, LeaveAndAttendance = 6, EmployeeAcknowledgments = 7
}

public sealed record ChecklistItem(string Name, string? Instructions, TaskResponsibility Responsibility,
    Guid? EmployeeId, int DueOffset, bool Mandatory, TaskVerification Verification, Guid? DocumentTypeId,
    Guid? ResponsibleDepartmentId = null, ClearanceCategory Category = ClearanceCategory.Other);

public sealed class OffboardingTemplate
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Name { get; private set; } = "";
    public string? Description { get; private set; }
    public Guid? SeparationReasonId { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public Guid? PositionId { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsDefault { get; private set; }
    public int Revision { get; private set; }
    public string ChecklistJson { get; private set; } = "[]";
    public byte[] RowVersion { get; private set; } = [];
    public ChecklistItem[] Checklist() => JsonSerializer.Deserialize<ChecklistItem[]>(ChecklistJson)!;

    private OffboardingTemplate() { }
    public OffboardingTemplate(Guid companyId) => CompanyId = companyId;

    public void Revise(string name, string? description, Guid? separationReasonId, Guid? departmentId, Guid? positionId,
        bool isActive, bool isDefault, ChecklistItem[] tasks)
    {
        if (isDefault && (!isActive || separationReasonId.HasValue || departmentId.HasValue || positionId.HasValue))
            throw new ArgumentException("A default template must be active and apply company-wide.");
        if (tasks is not { Length: >= 1 and <= 100 })
            throw new ArgumentException("Add between 1 and 100 checklist tasks.");
        var checklist = tasks.Select(task =>
        {
            if (task is null || !Enum.IsDefined(task.Responsibility) || !Enum.IsDefined(task.Verification) ||
                !Enum.IsDefined(task.Category) || task.ResponsibleDepartmentId == Guid.Empty ||
                task.DueOffset is < -365 or > 365 ||
                (task.Responsibility == TaskResponsibility.NamedEmployee) != task.EmployeeId.HasValue ||
                (task.Verification == TaskVerification.DocumentRequirement) != task.DocumentTypeId.HasValue ||
                task.Verification == TaskVerification.Acknowledgment && task.Responsibility != TaskResponsibility.Employee)
                throw new ArgumentException("Check the task assignment, verification, category, and due date offset.");
            return task with { Name = Required(task.Name, 150), Instructions = Optional(task.Instructions, 2000) };
        }).ToArray();
        Name = Required(name, 150);
        Description = Optional(description, 2000);
        SeparationReasonId = separationReasonId;
        DepartmentId = departmentId;
        PositionId = positionId;
        IsActive = isActive;
        IsDefault = isDefault;
        ChecklistJson = JsonSerializer.Serialize(checklist);
        Revision++;
    }

    public static string Required(string? value, int limit) =>
        Optional(value, limit) ?? throw new ArgumentException("Required text is missing.");

    public static string? Optional(string? value, int limit)
    {
        var text = value?.Trim();
        if (text?.Length > limit) throw new ArgumentException($"Text must be {limit} characters or fewer.");
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
