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
    public DateOnly? SignedDate { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? PositionId { get; set; }
    public string? JobTitle { get; set; }
    public string? Terms { get; set; }
    public string? Remarks { get; set; }
    public Guid? PreviousContractId { get; set; }
    public bool IsPrimary { get; set; } = true;
    public int Version { get; private set; } = 1;

    public void Revise() { EnsureDraft(); Version++; }
    public void Cancel() { EnsureDraft(); Status = EmploymentContractStatus.Cancelled; Version++; }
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
        JobTitle = Clean(JobTitle, 200, "Job title");
        Terms = Clean(Terms, 10000, "Terms");
        Remarks = Clean(Remarks, 2000, "Remarks");
        if (SignedDate == DateOnly.MinValue) throw new ArgumentException("Signed date is invalid.");
        if (PreviousContractId == Id) throw new ArgumentException("A contract cannot precede itself.");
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

    private static string? Clean(string? value, int max, string label)
    {
        value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (value?.Length > max) throw new ArgumentException($"{label} must be at most {max} characters.");
        return value;
    }
}
