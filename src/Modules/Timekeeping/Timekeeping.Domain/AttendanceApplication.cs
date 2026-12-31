namespace Timekeeping.Domain;

public enum AttendanceApplicationType
{
    Cto = 1, ChangeSchedule = 2, Dtr = 3, ExcuseTardiness = 4, OfficialBusiness = 5,
    RemoteWork = 6, Undertime = 7, RestDayWork = 8
}

public enum AttendanceApplicationStatus { Draft, Submitted, UnderApproval, Returned, Approved, Rejected, Withdrawn, Cancelled }

public sealed class AttendanceApplication
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public Guid EmployeeId { get; init; }
    public Guid AuthorUserId { get; init; }
    public DateOnly ApplicationDate { get; init; }
    public AttendanceApplicationType Type { get; init; }
    public Guid? DepartmentId { get; private set; }
    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public string Reason { get; private set; } = "";
    public string? Remarks { get; private set; }
    public string? EvidenceJson { get; private set; }
    public string? DetailsJson { get; private set; }
    public string? SubmittedSnapshotJson { get; private set; }
    public AttendanceApplicationStatus Status { get; private set; }
    public Guid? SubmissionKey { get; private set; }
    public Guid? SubmittedByUserId { get; private set; }
    public Guid? SubmittedByEmployeeId { get; private set; }
    public Guid? ApprovalRequestId { get; private set; }
    public Guid? LeaseToken { get; private set; }
    public DateTime? RetryAtUtc { get; private set; }
    public AttendanceApplicationStatus? CancellationTarget { get; private set; }
    public string? RoutingError { get; private set; }
    public int Version { get; private set; }

    public bool IsEditable => Status is AttendanceApplicationStatus.Draft or AttendanceApplicationStatus.Returned;
    public string Number => $"ATT-{ApplicationDate:yyyyMMdd}-{Id:N}";

    public void Edit(Guid? department, DateOnly from, DateOnly to, string? reason, string? remarks,
        string? evidenceJson, string? detailsJson)
    {
        if (!IsEditable) throw new InvalidOperationException("Only draft or returned applications can be edited.");
        if (!Enum.IsDefined(Type) || Type is AttendanceApplicationType.Cto or AttendanceApplicationType.ChangeSchedule)
            throw new ArgumentException("Use the originating module to file this application type.");
        if (from == default || to < from || to.DayNumber - from.DayNumber >= 93)
            throw new ArgumentException("Select an application range of 1 to 93 work dates.");
        Reason = reason?.Trim() ?? "";
        Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        if (Reason.Length is < 1 or > 1000 || Remarks is { Length: > 500 })
            throw new ArgumentException("Enter a reason of up to 1000 characters and remarks of up to 500 characters.");
        DepartmentId = department;
        From = from;
        To = to;
        EvidenceJson = evidenceJson;
        DetailsJson = detailsJson;
        Version++;
    }

    public void Submit(Guid author, Guid? filer, string snapshot, DateTime utc)
    {
        if (!IsEditable) throw new InvalidOperationException("Only draft or returned applications can be submitted.");
        SubmissionKey = Guid.NewGuid();
        SubmittedByUserId = author;
        SubmittedByEmployeeId = filer;
        ApprovalRequestId = null;
        CancellationTarget = null;
        RoutingError = null;
        SubmittedSnapshotJson = snapshot;
        RetryAtUtc = utc;
        LeaseToken = null;
        Status = AttendanceApplicationStatus.Submitted;
        Version++;
    }

    public void Claim(DateTime utc)
    {
        LeaseToken = Guid.NewGuid();
        RetryAtUtc = utc.AddMinutes(1);
        Version++;
    }

    public void RecordRequest(Guid request)
    {
        if (ApprovalRequestId is Guid existing && existing != request)
            throw new InvalidOperationException("The approval reference belongs to another submission.");
        ApprovalRequestId = request;
        Status = AttendanceApplicationStatus.UnderApproval;
        RetryAtUtc = null;
        Version++;
    }

    public void RoutingFailed(string error)
    {
        RoutingError = error;
        Status = AttendanceApplicationStatus.Returned;
        RetryAtUtc = null;
        Version++;
    }

    public void RequestCancellation(AttendanceApplicationStatus target)
    {
        if (target is not (AttendanceApplicationStatus.Returned or AttendanceApplicationStatus.Withdrawn or AttendanceApplicationStatus.Cancelled))
            throw new ArgumentException("Unsupported cancellation action.");
        if (IsEditable)
        {
            if (target != AttendanceApplicationStatus.Withdrawn)
                throw new InvalidOperationException("Withdraw this draft to close it.");
            Status = target;
        }
        else if (Status is AttendanceApplicationStatus.Submitted or AttendanceApplicationStatus.UnderApproval)
        {
            if (ApprovalRequestId is null)
                throw new InvalidOperationException("Approval routing is still in progress. Retry after it finishes.");
            if (CancellationTarget.HasValue && CancellationTarget != target)
                throw new InvalidOperationException("A different cancellation action is in progress.");
            CancellationTarget = target;
        }
        else throw new InvalidOperationException("This application can no longer be changed.");
        Version++;
    }

    public void Complete(AttendanceApplicationStatus outcome, Guid request)
    {
        if (Status is not (AttendanceApplicationStatus.Submitted or AttendanceApplicationStatus.UnderApproval))
            throw new InvalidOperationException("An outcome already completed this submission.");
        RecordRequest(request);
        Status = outcome == AttendanceApplicationStatus.Cancelled ? CancellationTarget ?? outcome : outcome;
        Version++;
    }

    public void CancelApproved()
    {
        if (Status != AttendanceApplicationStatus.Approved)
            throw new InvalidOperationException("Only an approved attendance authorization can be cancelled this way.");
        Status = AttendanceApplicationStatus.Cancelled;
        Version++;
    }
}

public sealed record AttendanceApplicationEvent(Guid CompanyId, Guid ApplicationId, int Version, string Action,
    AttendanceApplicationStatus Status, DateTime OccurredAtUtc, Guid? ActorUserId, string? Notes = null);
public sealed record AttendanceApprovalReceipt(Guid CompanyId, Guid EventId, Guid ApplicationId, Guid SubmissionKey, Guid RequestId);
public sealed record AttendanceAuthorization(Guid CompanyId, Guid ApplicationId, Guid EmployeeId, AttendanceApplicationType Type,
    DateOnly From, DateOnly To, Guid ApprovalRequestId, DateTime ApprovedAtUtc, string SnapshotJson);
