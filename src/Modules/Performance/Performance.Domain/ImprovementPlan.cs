using System.Text.Json;

namespace Performance.Domain;

public enum ImprovementPlanStatus { Draft = 1, Active, UnderReview, Completed, Extended, Cancelled }
public enum ImprovementOutcome { Met = 1, PartiallyMet, NotMet }
public sealed record ImprovementObjective(string Area, string Concern, string Measure, string ExpectedOutcome, string Support);
public sealed record ImprovementDefinition(string Title, DateOnly Start, DateOnly Target, DateOnly[] ReviewDates,
    ImprovementObjective[] Objectives, string? DevelopmentRecommendation)
{
    public void Validate()
    {
        if (!EvaluationValidation.Required(Title, 150) || Start == default || Target < Start ||
            ReviewDates is null || ReviewDates.Length is < 1 or > 24 || ReviewDates.Any(x => x < Start || x > Target) ||
            ReviewDates.Distinct().Count() != ReviewDates.Length || Objectives is null || Objectives.Length is < 1 or > 25 ||
            Objectives.Any(x => x is null || !EvaluationValidation.Required(x.Area, 150) || !EvaluationValidation.Required(x.Concern, 2000) ||
                !EvaluationValidation.Required(x.Measure, 2000) || !EvaluationValidation.Required(x.ExpectedOutcome, 2000) ||
                !EvaluationValidation.Required(x.Support, 2000)) || DevelopmentRecommendation?.Length > 2000)
            throw new ArgumentException("Provide a title, ordered dates, and objectives with concerns, measures, outcomes, and support.");
    }
}

public sealed class ImprovementPlan
{
    private ImprovementPlan() { }
    public ImprovementPlan(Guid company, Guid request, EvaluationEmploymentSnapshot employment, Guid reviewerId, string reviewer,
        Guid? finalResult, ImprovementDefinition definition)
    {
        if (request == Guid.Empty) throw new ArgumentException("Provide a valid plan request key.");
        CompanyId = company;
        CreationKey = request;
        EmployeeId = employment.EmployeeId;
        EmployeeName = employment.EmployeeName;
        EmployeeNumber = employment.EmployeeNumber;
        Edit(reviewerId, reviewer, finalResult, definition);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid CreationKey { get; private set; }
    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; } = "";
    public string EmployeeNumber { get; private set; } = "";
    public Guid SupervisorEmployeeId { get; private set; }
    public string SupervisorName { get; private set; } = "";
    public Guid? FinalResultId { get; private set; }
    public string Title { get; private set; } = "";
    public DateOnly StartDate { get; private set; }
    public DateOnly TargetDate { get; private set; }
    public string DefinitionJson { get; private set; } = "";
    public ImprovementPlanStatus Status { get; private set; } = ImprovementPlanStatus.Draft;
    public DateTime? ActivatedAtUtc { get; private set; }
    public DateTime? AcknowledgedAtUtc { get; private set; }
    public ImprovementOutcome? Outcome { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public int UpdateCount { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public bool IsActive => Status is ImprovementPlanStatus.Active or ImprovementPlanStatus.UnderReview or ImprovementPlanStatus.Extended;

    public ImprovementDefinition Definition() => JsonSerializer.Deserialize<ImprovementDefinition>(DefinitionJson)!;

    public void Edit(Guid supervisor, string supervisorName, Guid? finalResult, ImprovementDefinition definition)
    {
        if (Status != ImprovementPlanStatus.Draft) throw new InvalidOperationException("Only draft improvement plans can be edited.");
        if (supervisor == EmployeeId) throw new ArgumentException("Select an independent supervisor.");
        definition.Validate();
        SupervisorEmployeeId = supervisor;
        SupervisorName = supervisorName;
        FinalResultId = finalResult;
        SetDefinition(definition);
    }

    public void Activate(DateOnly today, DateTimeOffset now)
    {
        if (Status != ImprovementPlanStatus.Draft || today > TargetDate)
            throw new InvalidOperationException("Only a draft plan with a current target date can be activated.");
        Status = ImprovementPlanStatus.Active;
        ActivatedAtUtc = now.UtcDateTime;
    }

    public void Progress(bool review)
    {
        if (!IsActive) throw new InvalidOperationException("Only an active plan accepts progress reviews.");
        if (review) Status = ImprovementPlanStatus.UnderReview;
        UpdateCount++;
    }

    public void Extend(DateOnly newTarget, DateOnly[] reviewDates, DateOnly today)
    {
        if (!IsActive || newTarget <= TargetDate || newTarget < today || reviewDates is null || reviewDates.Length == 0 ||
            reviewDates.Any(x => x < today))
            throw new ArgumentException("Extend the target date and add at least one current or future review date.");
        var latest = Definition();
        var amended = latest with { Target = newTarget, ReviewDates = latest.ReviewDates.Concat(reviewDates).Distinct().Order().ToArray() };
        amended.Validate();
        SetDefinition(amended);
        Status = ImprovementPlanStatus.Extended;
        AcknowledgedAtUtc = null;
    }

    public void Acknowledge(DateTimeOffset now)
    {
        if (!IsActive || AcknowledgedAtUtc.HasValue) throw new InvalidOperationException("The current plan is not awaiting acknowledgment.");
        AcknowledgedAtUtc = now.UtcDateTime;
    }

    public void Complete(ImprovementOutcome outcome, DateTimeOffset now)
    {
        if (Status != ImprovementPlanStatus.UnderReview || !Enum.IsDefined(outcome))
            throw new InvalidOperationException("Record a review and a valid outcome before completing the plan.");
        Outcome = outcome;
        Status = ImprovementPlanStatus.Completed;
        ClosedAtUtc = now.UtcDateTime;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (Status is ImprovementPlanStatus.Completed or ImprovementPlanStatus.Cancelled)
            throw new InvalidOperationException("This improvement plan is closed.");
        Status = ImprovementPlanStatus.Cancelled;
        ClosedAtUtc = now.UtcDateTime;
    }

    private void SetDefinition(ImprovementDefinition definition)
    {
        Title = definition.Title.Trim();
        StartDate = definition.Start;
        TargetDate = definition.Target;
        DefinitionJson = JsonSerializer.Serialize(definition with { ReviewDates = definition.ReviewDates.Order().ToArray() });
    }
}

public sealed record ObjectiveUpdate(int Objective, string Progress, bool Met);
public sealed class ImprovementPlanEvent
{
    private ImprovementPlanEvent() { }
    public ImprovementPlanEvent(ImprovementPlan plan, string action, Guid actor, DateTimeOffset time, string? remarks,
        ObjectiveUpdate[]? objectives = null, DateOnly? previousTarget = null)
    {
        CompanyId = plan.CompanyId;
        PlanId = plan.Id;
        Action = action;
        ActorUserId = actor;
        OccurredAtUtc = time.UtcDateTime;
        Remarks = remarks;
        ObjectiveProgressJson = objectives is null ? null : JsonSerializer.Serialize(objectives);
        PreviousTarget = previousTarget;
        Target = plan.TargetDate;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid PlanId { get; private set; }
    public string Action { get; private set; } = "";
    public Guid ActorUserId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public string? Remarks { get; private set; }
    public string? ObjectiveProgressJson { get; private set; }
    public DateOnly? PreviousTarget { get; private set; }
    public DateOnly Target { get; private set; }
    public ObjectiveUpdate[] Objectives() => ObjectiveProgressJson is null ? [] : JsonSerializer.Deserialize<ObjectiveUpdate[]>(ObjectiveProgressJson)!;
}
