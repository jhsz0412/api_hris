namespace Benefits.Domain;

public enum BenefitRequestKind { Enrollment = 1, DependentCoverage, Application, Reimbursement, FinancialAssistance }
public enum BenefitRequestStatus { Draft = 1, Submitted, UnderApproval, Returned, Approved, Rejected, Withdrawn, Cancelled }
public enum BenefitUtilizationStatus { None = 0, Reserved, Utilized, Released, Reversed }
public enum BenefitSettlementStatus { NotApplicable = 0, Pending, Confirmed }

public sealed class BenefitRequest
{
    private BenefitRequest() { }

    public BenefitRequest(Guid id, Guid company, Guid employee, Guid actor, DateTimeOffset now)
    {
        if (id == Guid.Empty || employee == Guid.Empty || actor == Guid.Empty)
            throw new ArgumentException("Request, employment and actor identifiers are required.");
        Id = id;
        CompanyId = BenefitValidation.Company(company);
        EmployeeId = employee;
        CreatedByUserId = actor;
        CreatedAtUtc = now.UtcDateTime;
    }

    public Guid Id { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid PlanId { get; private set; }
    public Guid PlanRevisionId { get; private set; }
    public string PlanName { get; private set; } = "";
    public Guid? EnrollmentId { get; private set; }
    public Guid? DependentId { get; private set; }
    public Guid? EntitlementId { get; private set; }
    public BenefitRequestKind Kind { get; private set; }
    public BenefitRequestStatus Status { get; private set; } = BenefitRequestStatus.Draft;
    public BenefitUtilizationStatus UtilizationStatus { get; private set; }
    public BenefitSettlementStatus SettlementStatus { get; private set; }
    public DateOnly OccurrenceDate { get; private set; }
    public decimal? RequestedAmount { get; private set; }
    public decimal? ApprovedAmount { get; private set; }
    public string Reason { get; private set; } = "";
    public string? Remarks { get; private set; }
    public string? ReceiptReference { get; private set; }
    public Guid? DocumentId { get; private set; }
    public Guid? DocumentVersionId { get; private set; }
    public bool RequiresApproval { get; private set; }
    public Guid? SubmissionKey { get; private set; }
    public Guid? SubmittedByUserId { get; private set; }
    public DateTime? SubmittedAtUtc { get; private set; }
    public Guid? ApprovalId { get; private set; }
    public Guid? OutcomeId { get; private set; }
    public Guid? ReservationId { get; private set; }
    public Guid? UtilizationId { get; private set; }
    public BenefitRequestStatus? CancellationTarget { get; private set; }
    public string? DecisionReason { get; private set; }
    public string? SettlementReference { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool Editable => Status is BenefitRequestStatus.Draft or BenefitRequestStatus.Returned;
    public bool AwaitingApproval => RequiresApproval && Status is (BenefitRequestStatus.Submitted or BenefitRequestStatus.UnderApproval);
    public bool IsClaim => Kind is BenefitRequestKind.Reimbursement or BenefitRequestKind.FinancialAssistance;

    public void Edit(BenefitPlanRevision revision, BenefitRequestKind kind, DateOnly occurrence, Guid? enrollment,
        Guid? dependent, Guid? entitlement, decimal? amount, string reason, string? remarks, string? receipt,
        Guid? document, Guid? version)
    {
        if (!Editable) throw new InvalidOperationException("Only drafts and returned requests can be edited.");
        if (!Enum.IsDefined(kind) || occurrence == default)
            throw new ArgumentException("Provide a request type and occurrence date.");
        if (amount is decimal value && !BenefitValidation.MoneyPositive(value))
            throw new ArgumentException("Enter a positive amount or quantity with up to two decimal places.");
        if (!BenefitValidation.Required(reason, 1000)) throw new ArgumentException("Enter a request reason.");
        if (document.HasValue != version.HasValue || document == Guid.Empty || version == Guid.Empty)
            throw new ArgumentException("Select both the supporting document and its version.");
        PlanId = revision.PlanId;
        PlanRevisionId = revision.Id;
        PlanName = revision.Definition().Name;
        RequiresApproval = revision.Definition().RequiresApproval;
        Kind = kind;
        OccurrenceDate = occurrence;
        EnrollmentId = enrollment;
        DependentId = dependent;
        EntitlementId = entitlement;
        RequestedAmount = amount;
        Reason = reason.Trim();
        Remarks = BenefitValidation.Optional(remarks, 1000, "Remarks");
        ReceiptReference = BenefitValidation.Optional(receipt, 100, "Receipt reference")?.ToUpperInvariant();
        DocumentId = document;
        DocumentVersionId = version;
    }

    public void Submit(Guid key, Guid actor, Guid? reservation, DateTimeOffset now)
    {
        if (!Editable || key == Guid.Empty || key == SubmissionKey)
            throw new InvalidOperationException("A new submission key is required for an editable request.");
        SubmissionKey = key;
        SubmittedByUserId = actor;
        SubmittedAtUtc = now.UtcDateTime;
        ReservationId = reservation;
        UtilizationStatus = reservation.HasValue ? BenefitUtilizationStatus.Reserved : BenefitUtilizationStatus.None;
        ApprovalId = null;
        OutcomeId = null;
        DecisionReason = null;
        CancellationTarget = null;
        Status = BenefitRequestStatus.Submitted;
    }

    public void AttachApproval(Guid approvalId)
    {
        if (ApprovalId.HasValue && ApprovalId != approvalId)
            throw new InvalidOperationException("The approval reference does not match this request.");
        ApprovalId = approvalId;
        if (Status == BenefitRequestStatus.Submitted) Status = BenefitRequestStatus.UnderApproval;
    }

    public void RequestCancellation(BenefitRequestStatus target, string reason)
    {
        if (target is not (BenefitRequestStatus.Returned or BenefitRequestStatus.Withdrawn or BenefitRequestStatus.Cancelled))
            throw new ArgumentException("Select a valid cancellation action.");
        if (Status is not (BenefitRequestStatus.Draft or BenefitRequestStatus.Submitted or BenefitRequestStatus.UnderApproval
            or BenefitRequestStatus.Returned) || CancellationTarget.HasValue)
            throw new InvalidOperationException("This request cannot be cancelled or returned.");
        DecisionReason = BenefitValidation.Optional(reason, 1000, "Decision reason") ??
            throw new ArgumentException("Enter a decision reason.");
        CancellationTarget = target;
    }

    public void Resolve(BenefitRequestStatus status, decimal? amount, string? reason, Guid? utilization,
        Guid? outcome, bool monetary)
    {
        if (Status is not (BenefitRequestStatus.Submitted or BenefitRequestStatus.UnderApproval) &&
            (CancellationTarget != status || !Editable))
            throw new InvalidOperationException("This request has already been resolved.");
        if (status == BenefitRequestStatus.Approved)
        {
            if (RequestedAmount.HasValue && (!amount.HasValue || !BenefitValidation.MoneyPositive(amount.Value) ||
                amount > RequestedAmount))
                throw new ArgumentException("The approved amount must be positive and at most the requested amount.");
            if (amount != RequestedAmount && string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("Enter a reason for partial approval.");
            ApprovedAmount = amount;
            UtilizationId = utilization;
            SettlementStatus = IsClaim && monetary ? BenefitSettlementStatus.Pending : BenefitSettlementStatus.NotApplicable;
        }
        var decisionReason = BenefitValidation.Optional(reason, 1000, "Decision reason");
        UtilizationStatus = utilization.HasValue ? BenefitUtilizationStatus.Utilized :
            ReservationId.HasValue ? BenefitUtilizationStatus.Released : BenefitUtilizationStatus.None;
        Status = status;
        OutcomeId = outcome;
        DecisionReason = decisionReason;
        CancellationTarget = null;
    }

    public void Reverse(string reason)
    {
        if (Status != BenefitRequestStatus.Approved || UtilizationStatus != BenefitUtilizationStatus.Utilized ||
            SettlementStatus == BenefitSettlementStatus.Confirmed)
            throw new InvalidOperationException("Only approved, unsettled utilization can be reversed.");
        DecisionReason = BenefitValidation.Optional(reason, 1000, "Reversal reason") ??
            throw new ArgumentException("Enter a reversal reason.");
        UtilizationStatus = BenefitUtilizationStatus.Reversed;
        SettlementStatus = BenefitSettlementStatus.NotApplicable;
    }

    public void ConfirmSettlement(string? reference)
    {
        var value = BenefitValidation.Optional(reference, 150, "Settlement reference") ??
            throw new ArgumentException("Enter the confirmed settlement reference.");
        if (SettlementStatus == BenefitSettlementStatus.Confirmed && SettlementReference == value) return;
        if (Status != BenefitRequestStatus.Approved || SettlementStatus != BenefitSettlementStatus.Pending)
            throw new InvalidOperationException("Only approved, unsettled claims can be confirmed.");
        SettlementReference = value;
        SettlementStatus = BenefitSettlementStatus.Confirmed;
    }
}

public sealed class BenefitRequestEvent
{
    private BenefitRequestEvent() { }

    public BenefitRequestEvent(BenefitRequest request, string action, Guid? actor, DateTimeOffset now, Guid? sourceId = null)
    {
        if (sourceId.HasValue) Id = sourceId.Value;
        CompanyId = request.CompanyId;
        RequestId = request.Id;
        Status = request.Status;
        Action = action;
        ActorUserId = actor;
        OccurredAtUtc = now.UtcDateTime;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid RequestId { get; private set; }
    public BenefitRequestStatus Status { get; private set; }
    public string Action { get; private set; } = "";
    public Guid? ActorUserId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
}
