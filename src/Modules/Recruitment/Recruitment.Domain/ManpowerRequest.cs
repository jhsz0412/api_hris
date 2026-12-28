namespace Recruitment.Domain;

public enum ManpowerStatus { Draft = 1, Submitted, UnderApproval, Approved, Rejected, Returned, Cancelled }

public sealed class ManpowerRequest
{
    private ManpowerRequest() { }

    public ManpowerRequest(Guid companyId, Guid requesterEmployeeId, DateTime now)
    {
        if (companyId == Guid.Empty || requesterEmployeeId == Guid.Empty)
            throw new ArgumentException("A company employment is required to request headcount.");
        CompanyId = companyId;
        RequesterEmployeeId = requesterEmployeeId;
        Number = $"MR-{now:yyyyMMdd}-{Id.ToString("N")[..12].ToUpperInvariant()}";
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Number { get; private set; } = "";
    public Guid RequesterEmployeeId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid PositionId { get; private set; }
    public Guid EmploymentTypeId { get; private set; }
    public Guid ReasonId { get; private set; }
    public Guid PriorityId { get; private set; }
    public Guid? ReplacementEmployeeId { get; private set; }
    public string Justification { get; private set; } = "";
    public int RequestedHeadcount { get; private set; }
    public int? ApprovedHeadcount { get; private set; }
    public DateOnly TargetHiringDate { get; private set; }
    public decimal? CompensationMin { get; private set; }
    public decimal? CompensationMax { get; private set; }
    public string? Currency { get; private set; }
    public ManpowerStatus Status { get; private set; } = ManpowerStatus.Draft;
    public Guid? SubmissionKey { get; private set; }
    public Guid? ApprovalRequestId { get; private set; }
    public int? ApprovalWorkflowVersion { get; private set; }
    public ManpowerStatus? PendingClosure { get; private set; }
    public string? ClosureReason { get; private set; }
    public Guid? ClosureActor { get; private set; }
    public DateTime? NextAttemptUtc { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool Editable => Status is ManpowerStatus.Draft or ManpowerStatus.Returned;
    public bool Pending => Status is ManpowerStatus.Submitted or ManpowerStatus.UnderApproval;

    public void SetDetails(ManpowerDetails details)
    {
        RequireEditable();
        if (details.DepartmentId == Guid.Empty || details.PositionId == Guid.Empty || details.EmploymentTypeId == Guid.Empty ||
            details.ReasonId == Guid.Empty || details.PriorityId == Guid.Empty || details.TargetHiringDate == default)
            throw new ArgumentException("A department, position, employment type, reason, priority and target date are required.");
        if (details.Headcount is < 1 or > 1000) throw new ArgumentException("Requested headcount must be between 1 and 1000.");
        DepartmentId = details.DepartmentId;
        PositionId = details.PositionId;
        EmploymentTypeId = details.EmploymentTypeId;
        ReasonId = details.ReasonId;
        PriorityId = details.PriorityId;
        ReplacementEmployeeId = details.ReplacementEmployeeId;
        Justification = RequiredText(details.Justification, 3000, "Enter a justification of 1 to 3000 characters.");
        RequestedHeadcount = details.Headcount;
        TargetHiringDate = details.TargetHiringDate;
    }

    public void SetCompensation(decimal? minimum, decimal? maximum, string? currency)
    {
        RequireEditable();
        if (minimum is null && maximum is null && string.IsNullOrWhiteSpace(currency))
        {
            CompensationMin = CompensationMax = null;
            Currency = null;
            return;
        }
        var code = currency?.Trim().ToUpperInvariant();
        if (code is not { Length: 3 } || code.Any(c => !char.IsAsciiLetter(c)) ||
            minimum is null or < 0 or > 9999999999999999.99m || maximum is null or < 0 or > 9999999999999999.99m ||
            minimum > maximum || decimal.Round(minimum.Value, 2) != minimum || decimal.Round(maximum.Value, 2) != maximum)
            throw new ArgumentException("Enter an ordered compensation range with up to two decimal places and a three-letter currency code.");
        CompensationMin = minimum;
        CompensationMax = maximum;
        Currency = code;
    }

    public void Submit(DateTime now)
    {
        RequireEditable();
        Status = ManpowerStatus.Submitted;
        SubmissionKey = Guid.NewGuid();
        ApprovalRequestId = null;
        ApprovalWorkflowVersion = null;
        NextAttemptUtc = now;
        AttemptCount = 0;
    }

    public void AttachApproval(Guid id, int workflowVersion)
    {
        if (!Pending || id == Guid.Empty) throw new InvalidOperationException("The request is not pending approval.");
        if (ApprovalRequestId is Guid existing && existing != id) throw new InvalidOperationException("The approval cycle changed.");
        ApprovalRequestId = id;
        ApprovalWorkflowVersion = workflowVersion;
        Status = ManpowerStatus.UnderApproval;
        if (!PendingClosure.HasValue) NextAttemptUtc = null;
    }

    public void RequestClosure(ManpowerStatus requested, string? reason, Guid? actor, DateTime now)
    {
        if (requested is not (ManpowerStatus.Returned or ManpowerStatus.Cancelled)) throw new ArgumentOutOfRangeException(nameof(requested));
        var details = RequiredText(reason, 500, "Enter a reason of 1 to 500 characters.");
        if (Pending)
        {
            if (PendingClosure.HasValue) throw new InvalidOperationException("A return or cancellation is already in progress.");
            PendingClosure = requested;
            ClosureReason = details;
            ClosureActor = actor;
            NextAttemptUtc = now;
        }
        else if (Editable && requested == ManpowerStatus.Cancelled) Status = requested;
        else throw new InvalidOperationException("This request cannot be returned or cancelled in its current status.");
    }

    public void Finish(ManpowerStatus result, Guid? requestId)
    {
        if (!Pending || result is not (ManpowerStatus.Approved or ManpowerStatus.Rejected or ManpowerStatus.Cancelled or ManpowerStatus.Returned))
            throw new InvalidOperationException("This manpower request cannot be completed.");
        if (ApprovalRequestId.HasValue && ApprovalRequestId != requestId)
            throw new InvalidOperationException("The approval cycle changed.");
        if (result == ManpowerStatus.Approved && requestId is null)
            throw new InvalidOperationException("An approval receipt is required to approve headcount.");
        ApprovalRequestId = requestId;
        Status = result;
        ApprovedHeadcount = result == ManpowerStatus.Approved ? RequestedHeadcount : null;
        PendingClosure = null;
        ClosureReason = null;
        ClosureActor = null;
        NextAttemptUtc = null;
        AttemptCount = 0;
    }

    public void ScheduleRetry(DateTime now)
    {
        AttemptCount = Math.Min(AttemptCount + 1, 10);
        NextAttemptUtc = now.AddSeconds(Math.Min(15 * (1 << AttemptCount), 600));
    }

    public void RequireEditable()
    {
        if (!Editable) throw new InvalidOperationException("Only draft or returned requests can be edited.");
    }

    public void CheckVersion(byte[]? version)
    {
        if (version is not { Length: 8 } || !version.SequenceEqual(RowVersion))
            throw new InvalidOperationException("Record changed. Reload and try again.");
    }

    private static string RequiredText(string? value, int max, string message) =>
        value?.Trim() is { Length: > 0 } text && text.Length <= max ? text : throw new ArgumentException(message);
}

public record ManpowerDetails(Guid DepartmentId, Guid PositionId, Guid EmploymentTypeId, Guid ReasonId,
    Guid PriorityId, Guid? ReplacementEmployeeId, string? Justification, int Headcount, DateOnly TargetHiringDate);

public sealed class ManpowerHistory(Guid companyId, Guid requestId, ManpowerStatus status, string action,
    DateTime occurredAtUtc, Guid? userId, Guid? submissionKey, Guid? approvalRequestId, string? note = null)
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; } = companyId;
    public Guid RequestId { get; private set; } = requestId;
    public ManpowerStatus Status { get; private set; } = status;
    public string Action { get; private set; } = action;
    public DateTime OccurredAtUtc { get; private set; } = occurredAtUtc;
    public Guid? UserId { get; private set; } = userId;
    public Guid? SubmissionKey { get; private set; } = submissionKey;
    public Guid? ApprovalRequestId { get; private set; } = approvalRequestId;
    public string? Note { get; private set; } = note;
}

public sealed record ManpowerOutcomeReceipt(Guid CompanyId, Guid EventId, Guid RequestId, DateTime ReceivedAtUtc);

public sealed record ManpowerAttachment(Guid Id, Guid CompanyId, Guid RequestId, string StorageKey, string FileName,
    string ContentType, long Size, DateTime UploadedAtUtc, Guid UploadedByUserId);
