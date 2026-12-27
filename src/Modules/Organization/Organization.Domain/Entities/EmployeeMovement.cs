namespace Organization.Domain.Entities;

public sealed class EmployeeAssignment : ICompanyOwned
{
    public bool IsPrimary { get; set; } = true;
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid PositionId { get; set; }
    public Guid? SupervisorEmployeeId { get; set; }
    public Guid EmploymentTypeId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; private set; }
    public string Reason { get; set; } = string.Empty;
    public Guid? ChangedByUserId { get; set; }
    public Guid? PersonnelActionId { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool IsCurrent => EffectiveTo is null;

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for an assignment.");
        if (DepartmentId == Guid.Empty) throw new ArgumentException("Department is required for an assignment.");
        if (PositionId == Guid.Empty) throw new ArgumentException("Position is required for an assignment.");
        if (EmploymentTypeId == Guid.Empty) throw new ArgumentException("Employment type is required for an assignment.");
        if (SupervisorEmployeeId == EmployeeId)
            throw new ArgumentException("An employee cannot supervise themselves.");
        if (EffectiveFrom == default) throw new ArgumentException("Assignment effective date is required.");
        if (EffectiveTo.HasValue && EffectiveTo.Value < EffectiveFrom)
            throw new ArgumentException("Assignment effective end date cannot precede its effective start date.");
        Reason = NormalizeReason(Reason);
    }

    public void Close(DateOnly effectiveTo)
    {
        if (EffectiveTo.HasValue) throw new InvalidOperationException("The assignment is already closed.");
        if (effectiveTo < EffectiveFrom)
            throw new ArgumentException("An assignment period must end on or after its effective start date.");
        EffectiveTo = effectiveTo;
    }

    private static string NormalizeReason(string? value)
    {
        var reason = value?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("An assignment reason is required.");
        if (reason.Length > 500)
            throw new ArgumentException("Assignment reason must be at most 500 characters.");
        return reason;
    }
}

public sealed class EmployeeEmploymentHistory : ICompanyOwned
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Guid? PreviousStatusId { get; set; }
    public Guid NewStatusId { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid? ChangedByUserId { get; set; }
    public Guid? PersonnelActionId { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Validate()
    {
        if (EmployeeId == Guid.Empty) throw new ArgumentException("Employee is required for employment history.");
        if (NewStatusId == Guid.Empty) throw new ArgumentException("Employment status is required.");
        if (PreviousStatusId.HasValue && PreviousStatusId.Value == NewStatusId)
            throw new ArgumentException("The new employment status must differ from the previous status.");
        if (EffectiveDate == default) throw new ArgumentException("Employment status effective date is required.");
        Reason = NormalizeReason(Reason);
    }

    private static string NormalizeReason(string? value)
    {
        var reason = value?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("An employment status reason is required.");
        if (reason.Length > 500)
            throw new ArgumentException("Employment status reason must be at most 500 characters.");
        return reason;
    }
}
