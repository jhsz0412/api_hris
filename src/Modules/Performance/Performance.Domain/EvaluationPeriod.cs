namespace Performance.Domain;

public enum EvaluationPeriodStatus { Draft = 1, Open, InReview, Closed, Cancelled }
public enum EmployeeEvaluationStatus { Assigned = 1, Cancelled, SupervisorReview, FinalReview, UnderApproval, Finalized, Released, Acknowledged, Completed }

public sealed record EvaluationDeadlines(DateOnly GoalSetting, DateOnly SelfAssessment, DateOnly Supervisor, DateOnly FinalReview)
{
    public void Validate(DateOnly start, DateOnly end)
    {
        if (start == default || end < start || GoalSetting < start || SelfAssessment < end ||
            SelfAssessment < GoalSetting || Supervisor < SelfAssessment || FinalReview < Supervisor)
            throw new ArgumentException("Enter a valid coverage range and ordered deadlines, with self-assessment on or after coverage ends.");
    }
}

public sealed class EvaluationPeriod
{
    private EvaluationPeriod() { }
    public EvaluationPeriod(Guid companyId, string name, DateOnly start, DateOnly end, EvaluationDeadlines deadlines,
        EvaluationTemplateRevision revision, Guid? department, Guid? position, Guid? employmentType)
    {
        CompanyId = companyId;
        Configure(name, start, end, deadlines, revision, department, position, employmentType);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string Name { get; private set; } = "";
    public Guid EvaluationTypeId { get; private set; }
    public Guid TemplateRevisionId { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public Guid? PositionId { get; private set; }
    public Guid? EmploymentTypeId { get; private set; }
    public DateOnly CoverageStart { get; private set; }
    public DateOnly CoverageEnd { get; private set; }
    public EvaluationDeadlines Deadlines { get; private set; } = null!;
    public EvaluationPeriodStatus Status { get; private set; } = EvaluationPeriodStatus.Draft;
    public int AssignmentRevision { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Configure(string name, DateOnly start, DateOnly end, EvaluationDeadlines deadlines,
        EvaluationTemplateRevision revision, Guid? department, Guid? position, Guid? employmentType)
    {
        if (Status != EvaluationPeriodStatus.Draft) throw new InvalidOperationException("Only draft periods can be edited.");
        if (!EvaluationValidation.Required(name, 150)) throw new ArgumentException("Provide an evaluation period name.");
        if (revision.CompanyId != CompanyId) throw new ArgumentException("Select a template from this company.");
        ArgumentNullException.ThrowIfNull(deadlines);
        deadlines.Validate(start, end);
        var template = revision.Definition();
        DepartmentId = Intersect(department, template.DepartmentId);
        PositionId = Intersect(position, template.PositionId);
        EmploymentTypeId = Intersect(employmentType, template.EmploymentTypeId);
        Name = name.Trim();
        CoverageStart = start;
        CoverageEnd = end;
        Deadlines = deadlines;
        EvaluationTypeId = template.EvaluationTypeId;
        TemplateRevisionId = revision.Id;
    }

    public void Open(DateOnly today)
    {
        if (Status != EvaluationPeriodStatus.Draft) throw new InvalidOperationException("Only draft periods can be opened.");
        if (today > Deadlines.GoalSetting) throw new InvalidOperationException("Set a current goal-setting deadline before opening the period.");
        Status = EvaluationPeriodStatus.Open;
    }

    public void BeginReview()
    {
        if (Status != EvaluationPeriodStatus.Open) throw new InvalidOperationException("Only open periods can move into review.");
        Status = EvaluationPeriodStatus.InReview;
    }

    public void Extend(EvaluationDeadlines deadlines)
    {
        EnsureActive();
        ArgumentNullException.ThrowIfNull(deadlines);
        deadlines.Validate(CoverageStart, CoverageEnd);
        if (deadlines == Deadlines || deadlines.GoalSetting < Deadlines.GoalSetting ||
            deadlines.SelfAssessment < Deadlines.SelfAssessment || deadlines.Supervisor < Deadlines.Supervisor ||
            deadlines.FinalReview < Deadlines.FinalReview)
            throw new ArgumentException("Extend at least one deadline without shortening any deadline.");
        Deadlines = deadlines;
    }

    public void Close(bool hasPending)
    {
        if (Status != EvaluationPeriodStatus.InReview || hasPending)
            throw new InvalidOperationException("Only periods in review with no outstanding evaluations can be closed.");
        Status = EvaluationPeriodStatus.Closed;
    }

    public void Cancel()
    {
        if (Status is EvaluationPeriodStatus.Closed or EvaluationPeriodStatus.Cancelled)
            throw new InvalidOperationException("This period cannot be cancelled.");
        Status = EvaluationPeriodStatus.Cancelled;
    }

    public void Assign(DateOnly today)
    {
        if (Status != EvaluationPeriodStatus.Open || today > Deadlines.GoalSetting)
            throw new InvalidOperationException("Assignments require an open period within the goal-setting deadline.");
        AssignmentRevision++;
    }

    public void EnsureActive()
    {
        if (Status is not (EvaluationPeriodStatus.Open or EvaluationPeriodStatus.InReview))
            throw new InvalidOperationException("This operation requires an active period.");
    }

    private static Guid? Intersect(Guid? chosen, Guid? required)
    {
        if (chosen.HasValue && required.HasValue && chosen != required)
            throw new ArgumentException("Period eligibility must match the published template applicability.");
        return chosen ?? required;
    }
}

public sealed class PerformanceLifecycleEvent
{
    private PerformanceLifecycleEvent() { }
    public PerformanceLifecycleEvent(Guid companyId, Guid periodId, Guid? evaluationId, string action, Guid actorUserId,
        DateTimeOffset at, string? reason = null, Guid? previousReviewer = null, Guid? newReviewer = null,
        Guid? goalId = null, string? details = null)
    {
        CompanyId = companyId;
        PeriodId = periodId;
        EvaluationId = evaluationId;
        Action = action;
        ActorUserId = actorUserId;
        OccurredAtUtc = at.UtcDateTime;
        Reason = reason;
        PreviousReviewerId = previousReviewer;
        NewReviewerId = newReviewer;
        GoalId = goalId;
        Details = details;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid? EvaluationId { get; private set; }
    public string Action { get; private set; } = "";
    public Guid ActorUserId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public string? Reason { get; private set; }
    public Guid? PreviousReviewerId { get; private set; }
    public Guid? NewReviewerId { get; private set; }
    public Guid? GoalId { get; private set; }
    public string? Details { get; private set; }

    public static string RequiredReason(string? reason)
    {
        if (!EvaluationValidation.Required(reason, 2000)) throw new ArgumentException("Provide a reason of up to 2,000 characters.");
        return reason!.Trim();
    }
}
