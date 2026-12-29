using System.Text.Json;
using Performance.Domain;

namespace Performance.Application;

public sealed record PerformanceEvidence(Guid DocumentId, Guid VersionId, string Name);
public interface IPerformanceEvidence
{
    Task<PerformanceEvidence[]> ListAsync(Guid employee, bool self, CancellationToken ct);
}

public interface IPerformanceGoals
{
    Task<EvaluationGoal[]> ListAsync(Guid company, Guid evaluation, CancellationToken ct);
    Task<EvaluationGoal?> FindAsync(Guid company, Guid evaluation, Guid goal, CancellationToken ct);
    void Add(EvaluationGoal goal);
}

public sealed record PerformanceGoalInput(int Category, int Criterion, GoalTarget Target, byte[]? RowVersion);
public sealed record PerformanceGoalCommand(string Action, byte[] RowVersion, GoalTarget? Target, decimal? Actual,
    bool? QualitativeAchievement, string? Remarks, Guid? DocumentId, Guid? DocumentVersionId, string? Reason);
public sealed record PerformanceGoalView(Guid Id, int Category, int Criterion, decimal Weight, GoalTarget Target,
    PerformanceGoalStatus Status, GoalParticipant ProposedBy, decimal? Actual, decimal? Attainment, string? Remarks,
    bool? QualitativeAchievement, string? VerificationRemarks, PerformanceEvidence? Evidence, byte[] RowVersion);
public sealed record PerformanceGoalCriterion(int Category, int Criterion, string CategoryName, string Name, decimal Weight);
public sealed record PerformanceGoalsView(PerformanceGoalView[] Goals, PerformanceGoalCriterion[] Criteria,
    PerformanceEvidence[] Documents, GoalParticipant Participant, bool MayPropose, bool MayReport, Guid EmployeeId);

public sealed class PerformanceGoalService(IPerformanceGoals goals, IPerformanceEvaluations evaluations, IPerformanceDirectory directory,
    IPerformanceAccess access, IPerformanceEvidence evidence, TimeProvider clock)
{
    public async Task<PerformanceGoalsView> ListAsync(Guid evaluationId, bool self, CancellationToken ct)
    {
        var context = await LoadAsync(evaluationId, self, false, ct);
        var today = await directory.TodayAsync(context.Actor.CompanyId, ct);
        var attached = await evidence.ListAsync(context.Evaluation.EmployeeId, self, ct);
        var rows = await goals.ListAsync(context.Actor.CompanyId, evaluationId, ct);
        var active = context.Period.Status is EvaluationPeriodStatus.Open or EvaluationPeriodStatus.InReview;
        var open = active && context.Evaluation.Status == EmployeeEvaluationStatus.Assigned;
        var reviewerMayReport = active && !self && context.Evaluation.Status == EmployeeEvaluationStatus.SupervisorReview;
        return new(rows.Select(x => View(x, attached)).ToArray(), Criteria(context.Revision), attached, context.Participant,
            open && today <= context.Period.Deadlines.GoalSetting,
            (open || reviewerMayReport) && today <= (self ? context.Period.Deadlines.SelfAssessment : context.Period.Deadlines.Supervisor),
            context.Evaluation.EmployeeId);
    }

    public async Task<Guid> SaveAsync(Guid evaluationId, Guid? id, PerformanceGoalInput input, bool self, CancellationToken ct)
    {
        var context = await LoadAsync(evaluationId, self, true, ct);
        var today = await directory.TodayAsync(context.Actor.CompanyId, ct);
        RequireBy(today, context.Period.Deadlines.GoalSetting, "The goal-setting deadline has passed.");
        ArgumentNullException.ThrowIfNull(input.Target);
        var criterion = Criteria(context.Revision).SingleOrDefault(x => x.Category == input.Category && x.Criterion == input.Criterion)
            ?? throw new ArgumentException("Select a KPI criterion from this evaluation.");
        var current = id is Guid key ? await FindAsync(context, key, ct) : null;
        context.Evaluation.ChangeGoals();
        if (current is not null)
        {
            RequireVersion(current.RowVersion, input.RowVersion);
            if (current.Category != input.Category || current.Criterion != input.Criterion)
                throw new ArgumentException("The goal's linked KPI criterion cannot change.");
            current.Propose(context.Period, input.Target, context.Participant);
        }
        else
        {
            if ((await goals.ListAsync(context.Actor.CompanyId, evaluationId, ct)).Any(x =>
                x.Category == input.Category && x.Criterion == input.Criterion && x.Status != PerformanceGoalStatus.Cancelled))
                throw new InvalidOperationException("This KPI criterion already has a goal.");
            current = new(context.Evaluation, context.Period, input.Category, input.Criterion, criterion.Weight, input.Target, context.Participant);
            goals.Add(current);
        }
        Record(context, current, id.HasValue ? "Goal proposal updated" : "Goal proposed");
        await evaluations.SaveAsync(ct);
        return current.Id;
    }

    public async Task<Guid> CommandAsync(Guid evaluationId, Guid id, PerformanceGoalCommand input, bool self, CancellationToken ct)
    {
        var context = await LoadAsync(evaluationId, self, true, ct);
        var goal = await FindAsync(context, id, ct);
        RequireVersion(goal.RowVersion, input.RowVersion);
        var today = await directory.TodayAsync(context.Actor.CompanyId, ct);
        var action = input.Action;
        var reason = default(string);
        var details = default(string);
        context.Evaluation.ChangeGoals(!self && action is "progress" or "resolve");
        switch (action)
        {
            case "agree":
                RequireBy(today, context.Period.Deadlines.GoalSetting, "The goal-setting deadline has passed.");
                if (context.Participant == GoalParticipant.HumanResources)
                    reason = PerformanceLifecycleEvent.RequiredReason(input.Reason);
                goal.Agree(context.Participant);
                break;
            case "amend":
                RequireAdministrative(context);
                reason = PerformanceLifecycleEvent.RequiredReason(input.Reason);
                var previous = goal.Target;
                goal.Amend(context.Period, input.Target ?? throw new ArgumentException("Provide an amended target."));
                details = JsonSerializer.Serialize(new { Before = previous, After = goal.Target });
                break;
            case "progress":
                RequireBy(today, self ? context.Period.Deadlines.SelfAssessment : context.Period.Deadlines.Supervisor,
                    "The achievement reporting deadline has passed.");
                if (input.DocumentId.HasValue || input.DocumentVersionId.HasValue)
                {
                    var references = await evidence.ListAsync(context.Evaluation.EmployeeId, self, ct);
                    if (!references.Any(x => x.DocumentId == input.DocumentId && x.VersionId == input.DocumentVersionId))
                        throw new ArgumentException("Select evidence available to you in Employee Files.");
                }
                goal.UpdateProgress(input.Actual, input.Remarks, input.DocumentId, input.DocumentVersionId);
                break;
            case "resolve":
                if (context.Participant == GoalParticipant.Employee) throw new UnauthorizedAccessException();
                RequireBy(today, context.Period.Deadlines.Supervisor, "The supervisor evaluation deadline has passed.");
                goal.Resolve(input.QualitativeAchievement, input.Remarks);
                break;
            case "cancel":
                RequireAdministrative(context);
                reason = PerformanceLifecycleEvent.RequiredReason(input.Reason);
                goal.Cancel();
                break;
            default:
                throw new ArgumentException("Select a valid goal action.");
        }
        Record(context, goal, action switch
        {
            "agree" => "Goal agreed", "amend" => "Goal target amended", "progress" => "Goal progress updated",
            "resolve" => "Goal outcome verified", _ => "Goal cancelled",
        }, reason, details);
        await evaluations.SaveAsync(ct);
        return goal.Id;
    }

    private async Task<GoalContext> LoadAsync(Guid id, bool self, bool write, CancellationToken ct)
    {
        var actor = access.Require(self ? PerformancePermissions.Own : PerformancePermissions.EvaluationsRead, write);
        var evaluation = await evaluations.EvaluationAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (write && !self && actor.EmployeeId == evaluation.EmployeeId) throw new UnauthorizedAccessException();
        GoalParticipant participant;
        if (self)
        {
            if (actor.EmployeeId != evaluation.EmployeeId) throw new KeyNotFoundException();
            participant = GoalParticipant.Employee;
        }
        else if (actor.EmployeeId == evaluation.ReviewerEmployeeId) participant = GoalParticipant.Reviewer;
        else
        {
            if (!actor.CompanyWide) throw new KeyNotFoundException();
            if (write) access.Require(PerformancePermissions.EvaluationsManage, true);
            participant = GoalParticipant.HumanResources;
        }
        var period = await evaluations.PeriodAsync(actor.CompanyId, evaluation.PeriodId, ct) ?? throw new KeyNotFoundException();
        if (write) period.EnsureActive();
        var revision = await evaluations.RevisionAsync(actor.CompanyId, evaluation.TemplateRevisionId, false, ct)
            ?? throw new KeyNotFoundException();
        return new(actor, evaluation, period, revision, participant);
    }

    private void RequireAdministrative(GoalContext context)
    {
        if (context.Participant == GoalParticipant.Employee) throw new UnauthorizedAccessException();
        access.Require(PerformancePermissions.EvaluationsManage, true);
    }

    private async Task<EvaluationGoal> FindAsync(GoalContext context, Guid id, CancellationToken ct) =>
        await goals.FindAsync(context.Actor.CompanyId, context.Evaluation.Id, id, ct) ?? throw new KeyNotFoundException();

    private void Record(GoalContext context, EvaluationGoal goal, string action, string? reason = null, string? details = null) =>
        evaluations.Add(new PerformanceLifecycleEvent(context.Actor.CompanyId, context.Period.Id, context.Evaluation.Id,
            action, context.Actor.UserId, clock.GetUtcNow(), reason, goalId: goal.Id, details: details));

    private static PerformanceGoalView View(EvaluationGoal goal, PerformanceEvidence[] references) =>
        new(goal.Id, goal.Category, goal.Criterion, goal.Weight, goal.Target, goal.Status, goal.ProposedBy, goal.Actual, goal.Attainment(),
            goal.Remarks, goal.QualitativeAchievement, goal.VerificationRemarks,
            references.FirstOrDefault(x => x.DocumentId == goal.DocumentId && x.VersionId == goal.DocumentVersionId), goal.RowVersion);

    private static PerformanceGoalCriterion[] Criteria(EvaluationTemplateRevision revision) =>
        revision.Definition().Categories.SelectMany((category, index) => category.Criteria
            .Select((criterion, offset) => (criterion, offset)).Where(x => x.criterion.Kind == EvaluationCriterionKind.Kpi)
            .Select(x => new PerformanceGoalCriterion(index, x.offset, category.Name, x.criterion.Name, category.Weight * x.criterion.Weight / 100m)))
        .ToArray();

    private static void RequireBy(DateOnly today, DateOnly deadline, string message)
    {
        if (today > deadline) throw new InvalidOperationException(message);
    }

    private static void RequireVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !supplied.SequenceEqual(current))
            throw new InvalidOperationException("The goal changed. Reload and try again.");
    }

    private sealed record GoalContext(PerformanceActor Actor, EmployeeEvaluation Evaluation, EvaluationPeriod Period,
        EvaluationTemplateRevision Revision, GoalParticipant Participant);
}
