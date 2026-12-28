namespace PersonnelManagement.Domain;

public enum EmploymentContractStatus
{
    Draft = 1,
    PendingApproval = 2,
    Approved = 3,
    Active = 4,
    Rejected = 5,
    Completed = 6,
    Terminated = 7,
    Cancelled = 8
}

public sealed class EmploymentContract : ICompanyPersonnelRecord
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string ContractNumber { get; set; } = string.Empty;
    public string NormalizedContractNumber { get; private set; } = string.Empty;
    public Guid EmployeeId { get; set; }
    public Guid ContractTypeId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public DateOnly? ProbationStartDate { get; set; }
    public DateOnly? ProbationEndDate { get; set; }
    public string? Notes { get; set; }
    public EmploymentContractStatus Status { get; private set; } = EmploymentContractStatus.Draft;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool IsDraft => Status == EmploymentContractStatus.Draft;

    public void EnsureDraft()
    {
        if (!IsDraft) throw new InvalidOperationException("Only draft contracts can be changed.");
    }

    public void ApplyDraft(string contractNumber, Guid employeeId, Guid contractTypeId, DateOnly startDate,
        DateOnly? endDate, DateOnly? probationStartDate, DateOnly? probationEndDate, string? notes)
    {
        EnsureDraft();
        ContractNumber = contractNumber;
        EmployeeId = employeeId;
        ContractTypeId = contractTypeId;
        StartDate = startDate;
        EndDate = endDate;
        ProbationStartDate = probationStartDate;
        ProbationEndDate = probationEndDate;
        Notes = notes;
        Validate();
    }

    public void Validate()
    {
        ContractNumber = ContractNumber?.Trim() ?? string.Empty;
        NormalizedContractNumber = ContractNumber.ToUpperInvariant();
        Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
        if (string.IsNullOrWhiteSpace(ContractNumber))
            throw new ArgumentException("Contract number is required.");
        if (ContractNumber.Length > 50)
            throw new ArgumentException("Contract number must be at most 50 characters.");
        if (EmployeeId == Guid.Empty)
            throw new ArgumentException("An employee is required.");
        if (ContractTypeId == Guid.Empty)
            throw new ArgumentException("A contract type is required.");
        if (StartDate == default)
            throw new ArgumentException("Start date is required.");
        if (EndDate < StartDate)
            throw new ArgumentException("End date must be on or after the start date.");
        if (Notes is { Length: > 1000 })
            throw new ArgumentException("Notes must be at most 1000 characters.");
        if (ProbationStartDate.HasValue != ProbationEndDate.HasValue)
            throw new ArgumentException("Provide both probation start and end dates, or neither.");
        if (ProbationStartDate is DateOnly probationStart)
        {
            if (probationStart < StartDate)
                throw new ArgumentException("Probation start date must be on or after the contract start date.");
            if (ProbationEndDate < probationStart)
                throw new ArgumentException("Probation end date must be on or after the probation start date.");
            if (EndDate is DateOnly end && ProbationEndDate > end)
                throw new ArgumentException("Probation must end on or before the contract end date.");
        }
    }
}
