namespace Leave.Domain;

public sealed class LeaveSubmissionIntent : ICompanyLeaveRecord
{
    public Guid CompanyId { get; init; }
    public Guid Key { get; init; } = Guid.NewGuid();
    public Guid ApplicationId { get; init; }
    public Guid EmployeeId { get; init; }
    public Guid LeaveTypeId { get; init; }
    public Guid LeavePeriodId { get; init; }
    public Guid SubmittedByUserId { get; init; }
    public Guid? SubmittedByEmployeeId { get; init; }
    public decimal ReservedDays { get; init; }
    public DateTime SubmittedAtUtc { get; init; }
    public Guid? RequestId { get; private set; }
    public Guid? LeaseToken { get; private set; }
    public DateTime NextAttemptAtUtc { get; private set; }
    public int Attempts { get; private set; }
    public DateTime? FinishedAtUtc { get; private set; }
    public string? Error { get; private set; }

    public bool CanLease(DateTime now) => FinishedAtUtc is null && RequestId is null && NextAttemptAtUtc <= now;

    public Guid Lease(DateTime now)
    {
        if (!CanLease(now)) throw new InvalidOperationException("The submission is already being processed.");
        Attempts++;
        var token = Guid.NewGuid();
        LeaseToken = token;
        NextAttemptAtUtc = now.AddMinutes(2);
        return token;
    }

    public void Retry(DateTime now)
    {
        LeaseToken = null;
        NextAttemptAtUtc = now.AddSeconds(Math.Min(300, 5 * (1 << Math.Min(Attempts, 6))));
    }

    public void RecordRequest(Guid requestId)
    {
        if (RequestId is Guid recorded && recorded != requestId)
            throw new InvalidOperationException("The approval request does not match the saved leave cycle.");
        RequestId = requestId;
        LeaseToken = null;
    }

    public void Finish(DateTime now, string? error = null)
    {
        FinishedAtUtc = now;
        Error = error;
        LeaseToken = null;
    }
}

public sealed class LeaveApprovalReceipt : ICompanyLeaveRecord
{
    public Guid CompanyId { get; init; }
    public Guid EventId { get; init; }
    public Guid SubmissionKey { get; init; }
    public Guid RequestId { get; init; }
    public DateTime OccurredAtUtc { get; init; }
}
