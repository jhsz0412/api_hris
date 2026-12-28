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
    Cancelled = 8,
    Signed = 9,
    Superseded = 10,
    Expired = 11
}

public enum EmploymentContractKind { New = 1, Renewal = 2, Amendment = 3 }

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
    public EmploymentContractKind Kind { get; set; } = EmploymentContractKind.New;
    public Guid? SubmissionKey { get; private set; }
    public Guid? SubmittedByUserId { get; private set; }
    public Guid? ApprovalRequestId { get; private set; }
    public Guid? SignedByUserId { get; private set; }
    public Guid? SignedAttachmentId { get; private set; }
    public DateOnly? ActivatedDate { get; private set; }
    public DateOnly? TerminationDate { get; private set; }
    public string? TerminationReason { get; private set; }
    public Guid? SupersededByContractId { get; private set; }
    public int Version { get; private set; } = 1;

    public void Revise() { EnsureDraft(); Version++; }
    public void RecordSignedDocumentUpload()
    {
        if (Status != EmploymentContractStatus.Approved) throw new InvalidOperationException("Only approved contracts can receive a signed document.");
        Version++;
    }
    public void Cancel() { EnsureDraft(); Status = EmploymentContractStatus.Cancelled; Version++; }
    public void Submit(Guid key, Guid actor)
    {
        EnsureDraft();
        if (SignedDate is not null) throw new InvalidOperationException("Signature confirmation must follow approval.");
        SubmissionKey = key;
        SubmittedByUserId = actor;
        Status = EmploymentContractStatus.PendingApproval;
        Version++;
    }
    public void RecordRequest(Guid requestId)
    {
        if (Status != EmploymentContractStatus.PendingApproval) throw new InvalidOperationException("Contract is not pending approval.");
        if (ApprovalRequestId is Guid current && current != requestId) throw new InvalidOperationException("Approval request changed.");
        if (ApprovalRequestId == requestId) return;
        ApprovalRequestId = requestId;
        Version++;
    }
    public void RoutingFailed(Guid key)
    {
        if (Status != EmploymentContractStatus.PendingApproval || SubmissionKey != key || ApprovalRequestId is not null)
            throw new InvalidOperationException("The submission cannot be withdrawn after a request exists.");
        SubmissionKey = null;
        SubmittedByUserId = null;
        Status = EmploymentContractStatus.Draft;
        Version++;
    }
    public void ApplyApproval(EmploymentContractStatus decision)
    {
        if (Status != EmploymentContractStatus.PendingApproval) throw new InvalidOperationException("Contract is not pending approval.");
        if (decision is not (EmploymentContractStatus.Approved or EmploymentContractStatus.Rejected or EmploymentContractStatus.Cancelled))
            throw new ArgumentException("Invalid approval decision.");
        Status = decision;
        Version++;
    }
    public void ConfirmSignature(DateOnly date, Guid actor, Guid attachmentId)
    {
        if (Status != EmploymentContractStatus.Approved) throw new InvalidOperationException("Approval is required before signing.");
        if (date == default || actor == Guid.Empty || attachmentId == Guid.Empty) throw new ArgumentException("Signature date, actor and document are required.");
        SignedDate = date;
        SignedByUserId = actor;
        SignedAttachmentId = attachmentId;
        Status = EmploymentContractStatus.Signed;
        Version++;
    }
    public void Activate(DateOnly today)
    {
        if (Status != EmploymentContractStatus.Signed || StartDate > today || EndDate < today) throw new InvalidOperationException("Signed contract is not effective.");
        ActivatedDate = today;
        Status = EmploymentContractStatus.Active;
        Version++;
    }
    public void Expire(DateOnly today)
    {
        if (Status is not (EmploymentContractStatus.Active or EmploymentContractStatus.Signed) || EndDate is null || EndDate >= today)
            throw new InvalidOperationException("Contract has not expired.");
        Status = EmploymentContractStatus.Expired;
        Version++;
    }
    public void Supersede(Guid replacementId)
    {
        if (Status != EmploymentContractStatus.Active || replacementId == Guid.Empty) throw new InvalidOperationException("Only an active contract can be superseded.");
        SupersededByContractId = replacementId;
        Status = EmploymentContractStatus.Superseded;
        Version++;
    }
    public void Terminate(DateOnly date, string reason)
    {
        if (Status != EmploymentContractStatus.Active || date < StartDate || string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("An active contract and termination reason are required.");
        TerminationDate = date;
        TerminationReason = reason.Trim();
        Status = EmploymentContractStatus.Terminated;
        Version++;
    }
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
