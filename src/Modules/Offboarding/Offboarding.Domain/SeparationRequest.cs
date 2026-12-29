namespace Offboarding.Domain;

public enum SeparationState { Draft = 1, Submitted, UnderApproval, Approved, Returned, Rejected, Withdrawn, Cancelled }

public sealed record SeparationReferences(Guid? ContractId, Guid? DisciplinaryActionId, Guid? DocumentId, Guid? DocumentVersionId);
public sealed record SeparationEvent(Guid Id, Guid CompanyId, Guid RequestId, Guid? SubmissionKey, Guid? ApprovalId,
    Guid? ActorUserId, string Action, string? Remarks, DateTime AtUtc);

public sealed class SeparationRequest
{
    private SeparationRequest() { }
    public SeparationRequest(Guid company, Guid employee, bool employeeInitiated, DateOnly requested)
    {
        CompanyId = company;
        EmployeeId = employee;
        EmployeeInitiated = employeeInitiated;
        Requested = requested;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public bool EmployeeInitiated { get; private set; }
    public DateOnly Requested { get; private set; }
    public Guid ReasonId { get; private set; }
    public string Reason { get; private set; } = "";
    public string? ConfidentialRemarks { get; private set; }
    public DateOnly LastWorkingDay { get; private set; }
    public DateOnly EffectiveDate { get; private set; }
    public Guid? ContractId { get; private set; }
    public Guid? DisciplinaryActionId { get; private set; }
    public Guid? DocumentId { get; private set; }
    public Guid? DocumentVersionId { get; private set; }
    public SeparationState Status { get; private set; } = SeparationState.Draft;
    public Guid? SubmissionKey { get; private set; }
    public Guid? ApprovalId { get; private set; }
    public Guid? SubmissionActor { get; private set; }
    public Guid? ClosureActor { get; private set; }
    public SeparationState? ClosureIntent { get; private set; }
    public string? ClosureReason { get; private set; }
    public DateTime? NextAttemptUtc { get; private set; }
    public Guid? ConfirmedBy { get; private set; }
    public bool Current { get; private set; } = true;
    public DateTime? ConfirmedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<SeparationEvent> History { get; private set; } = [];
    public bool Pending => Status is SeparationState.Submitted or SeparationState.UnderApproval;
    public bool CanEdit => Status is SeparationState.Draft or SeparationState.Returned;
    public bool DulyAuthorized => ConfirmedAtUtc.HasValue && (Status == SeparationState.Approved ||
        EmployeeInitiated && Status is SeparationState.Returned or SeparationState.Rejected);

    public SeparationReferences References() => new(ContractId, DisciplinaryActionId, DocumentId, DocumentVersionId);

    public void Edit(Guid reasonId, string reason, string? confidential, DateOnly last, DateOnly effective,
        DateOnly employmentStart, SeparationReferences references, Guid actor, DateTime now)
    {
        if (!CanEdit || ConfirmedAtUtc.HasValue) throw new InvalidOperationException("This request cannot be amended.");
        if (reasonId == Guid.Empty || last < employmentStart || effective < last ||
            references.DocumentId.HasValue != references.DocumentVersionId.HasValue)
            throw new ArgumentException("Check the employment dates and exact document version.");
        ReasonId = reasonId;
        Reason = OffboardingTemplate.Required(reason, 2000);
        ConfidentialRemarks = OffboardingTemplate.Optional(confidential, 2000);
        LastWorkingDay = last;
        EffectiveDate = effective;
        (ContractId, DisciplinaryActionId, DocumentId, DocumentVersionId) = references;
        Record("Request saved", actor, null, now);
    }

    public void Submit(Guid actor, DateTime now)
    {
        if (!CanEdit || ConfirmedAtUtc.HasValue) throw new InvalidOperationException("This request cannot be submitted.");
        Status = SeparationState.Submitted;
        SubmissionKey = Guid.NewGuid();
        SubmissionActor = actor;
        ApprovalId = null;
        ClosureIntent = null;
        ClosureActor = null;
        ClosureReason = null;
        NextAttemptUtc = now;
        Record("Submitted", actor, null, now);
    }

    public void Confirm(Guid actor, string? basis, DateTime now)
    {
        if (ConfirmedAtUtc.HasValue) throw new InvalidOperationException("Authorization already recorded.");
        if (Status != SeparationState.Approved && !(EmployeeInitiated &&
            Status is SeparationState.Returned or SeparationState.Rejected))
            throw new InvalidOperationException("The request is not ready for HR authorization.");
        var reason = OffboardingTemplate.Required(basis, 2000);
        Current = true;
        ConfirmedBy = actor;
        ConfirmedAtUtc = now;
        Record("Separation authority confirmed", actor, reason, now);
    }

    public void RequestClosure(SeparationState target, Guid actor, string? reason, DateTime now)
    {
        if (ConfirmedAtUtc.HasValue || ClosureIntent.HasValue || !(Pending || CanEdit || Status == SeparationState.Approved))
            throw new InvalidOperationException("The request cannot be closed.");
        if (target is not (SeparationState.Returned or SeparationState.Withdrawn or SeparationState.Cancelled))
            throw new ArgumentException("Invalid closure.");
        var note = OffboardingTemplate.Required(reason, 2000);
        if (!Pending)
        {
            if (target == SeparationState.Returned && Status == SeparationState.Approved)
                throw new InvalidOperationException("An approved cycle cannot be returned.");
            Status = target;
            Current = target == SeparationState.Returned;
            Record(target.ToString(), actor, note, now);
            return;
        }
        ClosureIntent = target;
        ClosureActor = actor;
        ClosureReason = note;
        NextAttemptUtc = now;
        Record("Closure requested", actor, note, now);
    }

    public void Received(Guid approval, DateTime now)
    {
        if (ApprovalId.HasValue && ApprovalId != approval) throw new InvalidOperationException("Approval cycle mismatch.");
        if (Status == SeparationState.Submitted)
        {
            ApprovalId = approval;
            Status = SeparationState.UnderApproval;
            Record("Approval started", SubmissionActor, null, now);
        }
        NextAttemptUtc = ClosureIntent.HasValue ? now.AddSeconds(30) : null;
    }

    public void Finish(Guid? approval, SeparationState target, string? note, DateTime now)
    {
        if (!Pending) return;
        if (ApprovalId.HasValue && ApprovalId != approval) throw new InvalidOperationException("Approval cycle mismatch.");
        ApprovalId = approval;
        Status = target;
        Current = target is SeparationState.Approved or SeparationState.Returned;
        NextAttemptUtc = null;
        Record(target.ToString(), ClosureActor, note, now);
        ClosureIntent = null;
        ClosureReason = null;
        ClosureActor = null;
    }

    public void Retry(DateTime now) => NextAttemptUtc = now.AddSeconds(30);

    public void CheckVersion(byte[]? version)
    {
        if (version is null || !RowVersion.SequenceEqual(version))
            throw new InvalidOperationException("Separation request changed. Reload and retry.");
    }

    private void Record(string action, Guid? actor, string? note, DateTime now) =>
        History.Add(new(Guid.NewGuid(), CompanyId, Id, SubmissionKey, ApprovalId, actor, action, note, now));
}
