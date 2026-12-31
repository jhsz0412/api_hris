using System.Text.Json;

namespace Leave.Domain;

public enum LeaveApplicationStatus
{
    Draft = 1,
    SubmissionPending = 2,
    Pending = 3,
    Approved = 4,
    Rejected = 5,
    Cancelled = 6
}

public sealed class LeaveApplication : ICompanyLeaveRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public Guid EmployeeId { get; init; }
    public Guid AuthorUserId { get; init; }
    public Guid? OriginalApplicationId { get; init; }
    public bool CtoOnly { get; init; }
    public Guid LeaveTypeId { get; private set; }
    public Guid LeavePeriodId { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public bool HasExplicitDays { get; private set; }
    public decimal TotalDays { get; private set; }
    public string? SubmittedPolicyName { get; private set; }
    public byte[]? SubmittedPolicyVersion { get; private set; }
    public bool? SubmittedPaidLeave { get; private set; }
    public LeaveApplicationStatus Status { get; private set; } = LeaveApplicationStatus.Draft;
    public Guid? SubmissionKey { get; private set; }
    public string? SubmissionError { get; private set; }
    public int Revision { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<LeaveApplicationDay> Days { get; private set; } = [];

    public void SaveDraft(Guid leaveTypeId, Guid periodId, LeaveCalculation calculation, string? reason, bool explicitDays)
    {
        RequireDraft();
        var normalizedReason = reason?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedReason) || normalizedReason.Length > 1000)
            throw new ArgumentException("A reason of up to 1000 characters is required.");
        LeaveTypeId = leaveTypeId;
        LeavePeriodId = periodId;
        StartDate = calculation.StartDate;
        EndDate = calculation.EndDate;
        TotalDays = calculation.TotalDays;
        HasExplicitDays = explicitDays;
        Reason = normalizedReason;
        var selection = calculation.Days.ToDictionary(day => day.Date);
        Days.RemoveAll(day => !selection.ContainsKey(day.Date));
        foreach (var current in Days)
        {
            current.SetSnapshot(selection[current.Date]);
            selection.Remove(current.Date);
        }
        Days.AddRange(selection.Values.Select(day =>
        {
            var row = new LeaveApplicationDay { CompanyId = CompanyId, ApplicationId = Id, Date = day.Date };
            row.SetSnapshot(day);
            return row;
        }));
        MarkChanged();
    }

    public bool MatchesCalendar(LeaveCalculation calculation)
    {
        if (Days.Count != calculation.Days.Length || TotalDays != calculation.TotalDays) return false;
        var calculated = calculation.Days.ToDictionary(day => day.Date);
        return Days.All(day => calculated.TryGetValue(day.Date, out var current) && day.Matches(current));
    }

    public void RequireDraft()
    {
        if (Status != LeaveApplicationStatus.Draft)
            throw new InvalidOperationException("Only draft leave applications can be edited.");
    }

    public void MarkChanged() => Revision++;

    public void SnapshotPolicy(LeaveType type)
    {
        RequireDraft();
        SubmittedPolicyName = type.Name;
        SubmittedPolicyVersion = (byte[])type.RowVersion.Clone();
        SubmittedPaidLeave = type.IsPaid;
    }

    public void BeginSubmission(Guid key)
    {
        RequireDraft();
        SubmissionKey = key;
        SubmissionError = null;
        Status = LeaveApplicationStatus.SubmissionPending;
        MarkChanged();
    }

    public void ConfirmSubmission()
    {
        if (Status != LeaveApplicationStatus.SubmissionPending) return;
        Status = LeaveApplicationStatus.Pending;
        MarkChanged();
    }

    public void FailSubmission(string reason)
    {
        if (Status != LeaveApplicationStatus.SubmissionPending) throw new InvalidOperationException("Submission is no longer awaiting routing.");
        SubmissionKey = null;
        SubmissionError = reason;
        Status = LeaveApplicationStatus.Draft;
        MarkChanged();
    }

    public void ApplyOutcome(LeaveApplicationStatus status)
    {
        if (Status is not (LeaveApplicationStatus.SubmissionPending or LeaveApplicationStatus.Pending) ||
            status is not (LeaveApplicationStatus.Approved or LeaveApplicationStatus.Rejected or LeaveApplicationStatus.Cancelled))
            throw new InvalidOperationException("That approval outcome is invalid for this leave application.");
        Status = status;
        MarkChanged();
    }

    public void CancelApproved()
    {
        if (Status != LeaveApplicationStatus.Approved)
            throw new InvalidOperationException("Only approved leave can be cancelled by HR.");
        Status = LeaveApplicationStatus.Cancelled;
        MarkChanged();
    }
}

public enum LeaveApplicationEventKind
{
    Recorded = 1, DraftCreated, DraftCopied, RoutingStarted, RoutingFailed, Submitted,
    ApprovalApplied, ApprovedLeaveCancelled
}

public sealed class LeaveApplicationEvent : ICompanyLeaveRecord
{
    public Guid CompanyId { get; init; }
    public Guid ApplicationId { get; init; }
    public int Sequence { get; init; }
    public LeaveApplicationEventKind Kind { get; init; }
    public LeaveApplicationStatus Status { get; init; }
    public Guid? ActorUserId { get; init; }
    public string? Reason { get; init; }
    public DateTime OccurredAtUtc { get; init; }
}

public sealed class LeaveApplicationDay : ICompanyLeaveRecord
{
    public Guid CompanyId { get; init; }
    public Guid ApplicationId { get; init; }
    public DateOnly Date { get; init; }
    public LeaveDayPortion Portion { get; set; }
    public string? CalendarRevision { get; private set; }
    public string? CalendarTimeZoneId { get; private set; }
    public string? CoveredIntervalsJson { get; private set; }
    public decimal? HourlyDays { get; private set; }
    public int? CoveredMinutes { get; private set; }
    public DateTime? StartsAtLocal { get; private set; }
    public DateTime? EndsAtLocal { get; private set; }
    public decimal Days => HourlyDays ?? LeaveCalculator.PortionDays(Portion);

    internal void SetSnapshot(LeaveCalculatedDay day)
    {
        Portion = day.Portion;
        CalendarRevision = day.CalendarRevision;
        CalendarTimeZoneId = day.CalendarTimeZoneId;
        CoveredIntervalsJson = EncodeIntervals(day);
        HourlyDays = day.Portion == LeaveDayPortion.Hourly ? day.Days : null;
        CoveredMinutes = day.CoveredMinutes;
        StartsAtLocal = day.StartsAtLocal;
        EndsAtLocal = day.EndsAtLocal;
    }

    internal bool Matches(LeaveCalculatedDay day) =>
        Portion == day.Portion && CalendarRevision == day.CalendarRevision && CalendarTimeZoneId == day.CalendarTimeZoneId &&
        CoveredIntervalsJson == EncodeIntervals(day) && Days == day.Days &&
        StartsAtLocal == day.StartsAtLocal && EndsAtLocal == day.EndsAtLocal;

    public LeaveCalculatedDay Describe() => new(Date, Portion, Days, CalendarRevision, CalendarTimeZoneId,
        CoveredIntervalsJson is null ? null : JsonSerializer.Deserialize<LeaveCoveredInterval[]>(CoveredIntervalsJson),
        CoveredMinutes, StartsAtLocal, EndsAtLocal);

    private static string? EncodeIntervals(LeaveCalculatedDay day) =>
        day.CoveredIntervals is null ? null : JsonSerializer.Serialize(day.CoveredIntervals);
}

public sealed class LeaveAttachment : ICompanyLeaveRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CompanyId { get; init; }
    public Guid ApplicationId { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public long Length { get; init; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public LeaveAttachmentContent? Content { get; init; }
}

public sealed class LeaveAttachmentContent : ICompanyLeaveRecord
{
    public Guid CompanyId { get; init; }
    public Guid AttachmentId { get; init; }
    public required byte[] Bytes { get; init; }
}
