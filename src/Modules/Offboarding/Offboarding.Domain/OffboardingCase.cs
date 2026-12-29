namespace Offboarding.Domain;

public enum SeparationSource { Manual = 1, Request, Contract, DisciplinaryAction }
public enum OffboardingCaseState { Open = 1, Closed = 2, Cancelled = 3, PendingExecution = 4, Executed = 5 }
public enum ClearanceTaskStatus { Pending = 1, InProgress, Completed, Waived }
public enum OffboardingObligationKind { TaskFollowUp = 1, Contract, Leave, Scheduling, Other }
public enum OffboardingObligationStatus { Open = 1, Resolved, Waived }
public enum FinalPayHandoffStatus { Pending = 1, Requested, Completed, NotApplicable }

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
    public Guid? ReviewedByUserId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public string? ReviewRemarks { get; private set; }
    public string? ExecutionReference { get; private set; }
    public Guid? ExecutedByUserId { get; private set; }
    public DateTime? ExecutedAtUtc { get; private set; }
    public DateTime? ExecutionStartedAtUtc { get; private set; }
    public int ExecutionAttempts { get; private set; }
    public string? ExecutionLastError { get; private set; }
    public DateTime? ContractsCompletedAtUtc { get; private set; }
    public DateTime? LeaveCompletedAtUtc { get; private set; }
    public DateTime? SchedulingCompletedAtUtc { get; private set; }
    public DateTime? SeparationCompletedAtUtc { get; private set; }
    public DateTime? AccessCompletedAtUtc { get; private set; }
    public Guid? ClosedByUserId { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public string? ClosureRemarks { get; private set; }
    public Guid? CancelledByUserId { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }
    public string? CancelReason { get; private set; }
    public FinalPayHandoffStatus FinalPayStatus { get; private set; } = FinalPayHandoffStatus.Pending;
    public string? FinalPayReference { get; private set; }
    public string? FinalPayNotes { get; private set; }
    public Guid? FinalPayUpdatedByUserId { get; private set; }
    public DateTime? FinalPayUpdatedAtUtc { get; private set; }
    public int ChangeSequence { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<ClearanceTask> Tasks { get; private set; } = [];
    public List<ClearanceHistory> History { get; private set; } = [];
    public List<OffboardingObligation> Obligations { get; private set; } = [];
    public ExitInterview? ExitInterview { get; private set; }

    public bool HasExecutionStarted => ExecutionStartedAtUtc.HasValue || ExecutionAttempts > 0;
    public bool AllExecutionStepsCompleted => ContractsCompletedAtUtc.HasValue && LeaveCompletedAtUtc.HasValue &&
        SchedulingCompletedAtUtc.HasValue && SeparationCompletedAtUtc.HasValue && AccessCompletedAtUtc.HasValue;

    public bool IsFinalPayReady =>
        FinalPayStatus == FinalPayHandoffStatus.Completed && !string.IsNullOrWhiteSpace(FinalPayReference) ||
        FinalPayStatus == FinalPayHandoffStatus.NotApplicable && !string.IsNullOrWhiteSpace(FinalPayNotes);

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
        RecordHistory(action, task.Id, user, now, remarks);
    }

    public void RecordHistory(string action, Guid? taskId, Guid user, DateTime now, string? remarks)
    {
        ChangeSequence++;
        History.Add(new(Guid.NewGuid(), CompanyId, Id, taskId,
            OffboardingTemplate.Required(action, 40), user, now, OffboardingTemplate.Optional(remarks, 2000)));
    }

    public void ApproveReview(Guid user, DateTime now, string? remarks)
    {
        if (Status != OffboardingCaseState.Open)
            throw new InvalidOperationException("Only open offboarding cases can be reviewed.");
        var note = OffboardingTemplate.Optional(remarks, 2000);
        Status = OffboardingCaseState.PendingExecution;
        ReviewedByUserId = user;
        ReviewedAtUtc = now;
        ReviewRemarks = note;
        RecordHistory("review-approved", null, user, now, note);
    }

    public void ReopenReview(Guid user, DateTime now, string? reason)
    {
        if (Status != OffboardingCaseState.PendingExecution)
            throw new InvalidOperationException("Only offboarding pending execution can have its review reopened.");
        if (HasExecutionStarted)
            throw new InvalidOperationException("Review cannot be reopened after execution has started.");
        var note = OffboardingTemplate.Required(reason, 2000);
        Status = OffboardingCaseState.Open;
        ReviewedByUserId = null;
        ReviewedAtUtc = null;
        ReviewRemarks = null;
        RecordHistory("review-reopened", null, user, now, note);
    }

    public void Cancel(Guid user, DateTime now, string? reason)
    {
        if (Status is not (OffboardingCaseState.Open or OffboardingCaseState.PendingExecution))
            throw new InvalidOperationException("Only open or pending-execution offboarding cases can be cancelled.");
        if (HasExecutionStarted)
            throw new InvalidOperationException("Offboarding cannot be cancelled after execution has started.");
        var note = OffboardingTemplate.Required(reason, 2000);
        Status = OffboardingCaseState.Cancelled;
        CancelledByUserId = user;
        CancelledAtUtc = now;
        CancelReason = note;
        RecordHistory("cancelled", null, user, now, note);
    }

    public void BeginExecution(Guid user, DateTime now)
    {
        if (Status != OffboardingCaseState.PendingExecution)
            throw new InvalidOperationException("Only offboarding pending execution can be executed.");
        ExecutionReference ??= $"OFF-{Id:N}";
        ExecutionStartedAtUtc ??= now;
        ExecutionAttempts++;
        ExecutionLastError = null;
        RecordHistory("execution-started", null, user, now, $"Attempt {ExecutionAttempts}");
    }

    public void CompleteExecutionStep(OffboardingObligationKind step, Guid user, DateTime now)
    {
        if (Status != OffboardingCaseState.PendingExecution)
            throw new InvalidOperationException("Only offboarding pending execution can execute steps.");
        var action = step switch
        {
            OffboardingObligationKind.Contract => "execution-contract",
            OffboardingObligationKind.Leave => "execution-leave",
            OffboardingObligationKind.Scheduling => "execution-scheduling",
            _ => throw new ArgumentException("Select a valid execution step.")
        };
        switch (step)
        {
            case OffboardingObligationKind.Contract: ContractsCompletedAtUtc ??= now; break;
            case OffboardingObligationKind.Leave: LeaveCompletedAtUtc ??= now; break;
            case OffboardingObligationKind.Scheduling: SchedulingCompletedAtUtc ??= now; break;
        }
        RecordHistory(action, null, user, now, null);
    }

    public void CompleteSeparationStep(Guid user, DateTime now)
    {
        if (Status != OffboardingCaseState.PendingExecution)
            throw new InvalidOperationException("Only offboarding pending execution can execute steps.");
        SeparationCompletedAtUtc ??= now;
        RecordHistory("execution-separation", null, user, now, ExecutionReference);
    }

    public void CompleteAccessStep(Guid user, DateTime now)
    {
        if (Status != OffboardingCaseState.PendingExecution)
            throw new InvalidOperationException("Only offboarding pending execution can execute steps.");
        AccessCompletedAtUtc ??= now;
        RecordHistory("execution-access", null, user, now, null);
    }

    public void RecordExecutionFailure(string error, Guid user, DateTime now)
    {
        if (Status != OffboardingCaseState.PendingExecution)
            return;
        var text = string.IsNullOrWhiteSpace(error) ? "Execution failed." : error.Trim();
        if (text.Length > 2000) text = text[..2000];
        ExecutionLastError = text;
        RecordHistory("execution-failed", null, user, now, text);
    }

    public void MarkExecuted(Guid user, DateTime now)
    {
        if (Status != OffboardingCaseState.PendingExecution)
            throw new InvalidOperationException("Only offboarding pending execution can be completed.");
        if (!AllExecutionStepsCompleted)
            throw new InvalidOperationException("All execution steps must complete before execution is finalized.");
        Status = OffboardingCaseState.Executed;
        ExecutedByUserId = user;
        ExecutedAtUtc = now;
        ExecutionLastError = null;
        RecordHistory("executed", null, user, now, ExecutionReference);
    }

    public void UpdateFinalPay(FinalPayHandoffStatus status, string? reference, string? notes, Guid user, DateTime now)
    {
        if (Status is OffboardingCaseState.Cancelled or OffboardingCaseState.Closed)
            throw new InvalidOperationException("Final pay handoff cannot be changed for a closed or cancelled offboarding case.");
        if (status is not (FinalPayHandoffStatus.Requested or FinalPayHandoffStatus.Completed or FinalPayHandoffStatus.NotApplicable))
            throw new ArgumentException("Select a valid final pay handoff status.");
        var payReference = OffboardingTemplate.Optional(reference, 200);
        var payNotes = OffboardingTemplate.Optional(notes, 2000);
        if (status == FinalPayHandoffStatus.Completed && payReference is null)
            throw new ArgumentException("A final pay reference is required when the handoff is completed.");
        if (status == FinalPayHandoffStatus.NotApplicable && payNotes is null)
            throw new ArgumentException("Document why final pay is not applicable.");
        FinalPayStatus = status;
        FinalPayReference = payReference;
        FinalPayNotes = payNotes;
        FinalPayUpdatedByUserId = user;
        FinalPayUpdatedAtUtc = now;
        RecordHistory("final-pay", null, user, now, status switch
        {
            FinalPayHandoffStatus.Completed => $"Completed: {payReference}",
            FinalPayHandoffStatus.NotApplicable => "Not applicable",
            _ => "Requested"
        });
    }

    public void Close(Guid user, DateTime now, string? remarks)
    {
        if (Status != OffboardingCaseState.Executed)
            throw new InvalidOperationException("Only executed offboarding cases can be closed.");
        if (!IsFinalPayReady)
            throw new InvalidOperationException("Complete the final pay handoff before closing this offboarding case.");
        var note = OffboardingTemplate.Optional(remarks, 2000);
        Status = OffboardingCaseState.Closed;
        ClosedByUserId = user;
        ClosedAtUtc = now;
        ClosureRemarks = note;
        RecordHistory("closed", null, user, now, note);
    }

    public OffboardingObligation AddObligation(OffboardingObligationKind kind, string referenceKey,
        string description, Guid? taskId, Guid user, DateTime now)
    {
        if (Status is OffboardingCaseState.Cancelled or OffboardingCaseState.Closed)
            throw new InvalidOperationException("Obligations cannot be added to a closed or cancelled offboarding case.");
        var key = OffboardingTemplate.Required(referenceKey, 200);
        var existing = Obligations.FirstOrDefault(x => x.Kind == kind && x.ReferenceKey == key);
        if (existing is not null) return existing;
        var obligation = new OffboardingObligation(CompanyId, Id, kind, key, description, taskId, user, now);
        Obligations.Add(obligation);
        return obligation;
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

public sealed class OffboardingObligation
{
    private OffboardingObligation() { }

    internal OffboardingObligation(Guid companyId, Guid caseId, OffboardingObligationKind kind,
        string referenceKey, string description, Guid? taskId, Guid user, DateTime now)
    {
        if (companyId == Guid.Empty || caseId == Guid.Empty)
            throw new ArgumentException("An obligation requires a company and offboarding case.");
        CompanyId = companyId;
        CaseId = caseId;
        Kind = kind;
        ReferenceKey = OffboardingTemplate.Required(referenceKey, 200);
        Description = OffboardingTemplate.Required(description, 2000);
        TaskId = taskId;
        InitiatedByUserId = user;
        InitiatedAtUtc = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid CaseId { get; private set; }
    public OffboardingObligationKind Kind { get; private set; }
    public string ReferenceKey { get; private set; } = "";
    public Guid? TaskId { get; private set; }
    public string Description { get; private set; } = "";
    public OffboardingObligationStatus Status { get; private set; } = OffboardingObligationStatus.Open;
    public Guid InitiatedByUserId { get; private set; }
    public DateTime InitiatedAtUtc { get; private set; }
    public Guid? ResolvedByUserId { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public string? ResolutionRemarks { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void CheckVersion(byte[]? version)
    {
        if (version is null || !RowVersion.SequenceEqual(version))
            throw new InvalidOperationException("Offboarding obligation changed. Reload and retry.");
    }

    public void Resolve(Guid user, DateTime now, string? remarks)
    {
        if (Status != OffboardingObligationStatus.Open)
            throw new InvalidOperationException("Only open obligations can be resolved.");
        Status = OffboardingObligationStatus.Resolved;
        ResolvedByUserId = user;
        ResolvedAtUtc = now;
        ResolutionRemarks = OffboardingTemplate.Optional(remarks, 2000);
    }

    public void Waive(Guid user, DateTime now, string? reason)
    {
        if (Status != OffboardingObligationStatus.Open)
            throw new InvalidOperationException("Only open obligations can be waived.");
        var note = OffboardingTemplate.Required(reason, 2000);
        Status = OffboardingObligationStatus.Waived;
        ResolvedByUserId = user;
        ResolvedAtUtc = now;
        ResolutionRemarks = note;
    }

    public void Reopen(Guid user, DateTime now, string? reason)
    {
        if (Status == OffboardingObligationStatus.Open)
            throw new InvalidOperationException("This obligation is already open.");
        _ = OffboardingTemplate.Required(reason, 2000);
        Status = OffboardingObligationStatus.Open;
        ResolvedByUserId = null;
        ResolvedAtUtc = null;
        ResolutionRemarks = null;
    }
}
