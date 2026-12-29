using System.Text.Json;
using Performance.Domain;

namespace Performance.Application;

public interface ISupervisorReviews
{
    Task<SupervisorReview?> FindAsync(Guid company, Guid evaluation, int reviewerRevision, CancellationToken ct);
    Task<SupervisorReviewSubmission[]> SubmissionsAsync(Guid company, Guid review, CancellationToken ct);
    void Add(SupervisorReview review);
    void Add(SupervisorReviewSubmission submission);
}

public sealed record SupervisorReviewInput(SupervisorReviewContent Content, byte[]? RowVersion, bool Submit);
public sealed record SupervisorReviewReturn(byte[] RowVersion, string Reason);
public sealed record SupervisorSubmissionView(int Number, DateTime SubmittedAtUtc, SupervisorReviewContent Content,
    EvaluationScore Score, SubmittedGoalProgress[] Goals);
public sealed record SupervisorReviewView(SupervisorReviewStatus? Status, SupervisorReviewContent? Draft, byte[]? RowVersion,
    SupervisorSubmissionView[] History, AssessmentRating[] SelfRatings, EvaluationScore? SelfScore, string? ReturnReason,
    RatingLevel[] Levels, EvaluationTemplateDefinition Template, DateOnly Deadline, bool Editable, bool CanReturn, bool AssignedReviewer);

public sealed class SupervisorReviewService(ISupervisorReviews reviews, ISelfAssessments selfAssessments, IPerformanceEvaluations evaluations,
    IPerformanceGoals goals, IPerformanceAccess access, IPerformanceDirectory directory, TimeProvider clock)
{
    public Task<PerformanceEvaluationRow[]> QueueAsync(Guid? period, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsRead, false);
        var reviewer = actor.EmployeeId ?? throw new UnauthorizedAccessException();
        return evaluations.EvaluationRowsAsync(actor.CompanyId, period, null, reviewer, ct);
    }

    public async Task<SupervisorReviewView> GetAsync(Guid id, CancellationToken ct)
    {
        var context = await LoadAsync(id, false, ct);
        if (context.Actor.EmployeeId == context.Evaluation.EmployeeId) throw new UnauthorizedAccessException();
        var review = await reviews.FindAsync(context.Actor.CompanyId, id, context.Evaluation.ReviewerRevision, ct);
        var versions = await ReadSubmissionsAsync(context, review, ct);
        var assessment = await selfAssessments.FindAsync(context.Actor.CompanyId, id, ct);
        var self = assessment?.SubmissionNumber > 0
            ? (await selfAssessments.SubmissionsAsync(context.Actor.CompanyId, assessment.Id, ct)).FirstOrDefault()?.Content()
            : null;
        var today = await directory.TodayAsync(context.Actor.CompanyId, ct);
        var assigned = IsReviewer(context);
        return new(assigned || versions.Length > 0 ? review?.Status : null,
            assigned ? review?.Content() : null, assigned || versions.Length > 0 ? review?.RowVersion : null,
            versions, self?.Ratings ?? [], self is null ? null : EvaluationScoring.ForSelf(context.Revision, self.Ratings),
            assigned || versions.Length > 0 ? review?.ReturnReason : null, context.Revision.Ratings().Levels, context.Revision.Definition(),
            context.Period.Deadlines.Supervisor, assigned && CanEdit(context, today) && review?.IsSubmitted != true,
            context.Evaluation.Status == EmployeeEvaluationStatus.FinalReview && review?.IsSubmitted == true, assigned);
    }

    public async Task<EvaluationScore> PreviewAsync(Guid id, SupervisorReviewContent content, CancellationToken ct)
    {
        var context = await LoadAsync(id, true, ct);
        await RequireReviewerAsync(context, ct);
        return EvaluationScoring.Calculate(context.Revision, content.Criteria);
    }

    public async Task<Guid> SaveAsync(Guid id, SupervisorReviewInput input, CancellationToken ct)
    {
        var context = await LoadAsync(id, true, ct);
        var today = await RequireReviewerAsync(context, ct);
        ArgumentNullException.ThrowIfNull(input.Content);
        var review = await reviews.FindAsync(context.Actor.CompanyId, id, context.Evaluation.ReviewerRevision, ct);
        if (input.Submit && review?.IsSubmitted == true && review.ContentJson == JsonSerializer.Serialize(input.Content))
            return review.Id;
        if (!CanEdit(context, today)) throw new InvalidOperationException("The evaluation is outside the supervisor evaluation window.");
        if (review is not null) CheckVersion(review.RowVersion, input.RowVersion);
        input.Content.Validate(context.Revision, input.Submit);
        var required = context.Revision.Definition().RequiresSelfAssessment;
        EvaluationScore? score = null;
        SubmittedGoalProgress[] progress = [];
        if (input.Submit)
        {
            if (context.Evaluation.Status == EmployeeEvaluationStatus.Assigned && today <= context.Period.Deadlines.SelfAssessment)
                throw new InvalidOperationException("Wait for the employee submission or the end of the self-assessment window.");
            var linkedGoals = await goals.ListAsync(context.Actor.CompanyId, id, ct);
            if (linkedGoals.Any(x => x.Status is PerformanceGoalStatus.Agreed or PerformanceGoalStatus.InProgress))
                throw new InvalidOperationException("Verify achievement for each agreed goal before submitting the supervisor review.");
            progress = linkedGoals.Where(x => x.Status is PerformanceGoalStatus.Achieved or PerformanceGoalStatus.NotAchieved)
                .Select(x => new SubmittedGoalProgress(x.Id, x.Target.Title, x.Actual, x.Attainment(), x.VerificationRemarks)).ToArray();
            score = EvaluationScoring.Calculate(context.Revision, input.Content.Criteria);
        }
        if (review is null)
        {
            review = new(context.Evaluation);
            reviews.Add(review);
        }
        review.Save(input.Content);
        if (score is not null)
        {
            context.Evaluation.SubmitSupervisorReview(required);
            reviews.Add(review.Submit(score, progress, context.Actor.UserId, clock.GetUtcNow()));
        }
        else context.Evaluation.ChangeSupervisorReview(required);
        Record(context, input.Submit ? "Supervisor review submitted" : "Supervisor review draft saved");
        await evaluations.SaveAsync(ct);
        return review.Id;
    }

    public async Task<Guid> ReturnAsync(Guid id, SupervisorReviewReturn input, CancellationToken ct)
    {
        var manager = access.Require(PerformancePermissions.EvaluationsManage, true);
        var context = await LoadAsync(id, true, ct);
        if (manager.EmployeeId == context.Evaluation.EmployeeId || manager.EmployeeId == context.Evaluation.ReviewerEmployeeId)
            throw new UnauthorizedAccessException();
        context.Period.EnsureActive();
        var review = await reviews.FindAsync(manager.CompanyId, id, context.Evaluation.ReviewerRevision, ct) ?? throw new KeyNotFoundException();
        CheckVersion(review.RowVersion, input.RowVersion);
        review.Return(input.Reason);
        context.Evaluation.ReturnSupervisorReview();
        Record(context, "Supervisor review returned", review.ReturnReason);
        await evaluations.SaveAsync(ct);
        return review.Id;
    }

    private async Task<ReviewContext> LoadAsync(Guid id, bool write, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsRead, write);
        var evaluation = await evaluations.EvaluationAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (!actor.CompanyWide && evaluation.ReviewerEmployeeId != actor.EmployeeId) throw new KeyNotFoundException();
        var period = await evaluations.PeriodAsync(actor.CompanyId, evaluation.PeriodId, ct) ?? throw new KeyNotFoundException();
        var revision = await evaluations.RevisionAsync(actor.CompanyId, evaluation.TemplateRevisionId, false, ct) ?? throw new KeyNotFoundException();
        return new(actor, evaluation, period, revision);
    }

    private async Task<DateOnly> RequireReviewerAsync(ReviewContext context, CancellationToken ct)
    {
        if (!IsReviewer(context)) throw new UnauthorizedAccessException();
        var today = await directory.TodayAsync(context.Actor.CompanyId, ct);
        var employees = await directory.EmploymentsAsync(context.Actor.CompanyId, today, ct);
        var reviewer = employees.SingleOrDefault(x => x.Snapshot.EmployeeId == context.Actor.EmployeeId);
        var employee = employees.SingleOrDefault(x => x.Snapshot.EmployeeId == context.Evaluation.EmployeeId);
        if (reviewer?.Eligible != true || employee is null || reviewer.PersonId == employee.PersonId)
            throw new UnauthorizedAccessException();
        return today;
    }

    private static bool IsReviewer(ReviewContext context) => context.Actor.EmployeeId == context.Evaluation.ReviewerEmployeeId &&
        context.Actor.EmployeeId != context.Evaluation.EmployeeId;

    private static bool CanEdit(ReviewContext context, DateOnly today) =>
        context.Period.Status is EvaluationPeriodStatus.Open or EvaluationPeriodStatus.InReview && today <= context.Period.Deadlines.Supervisor &&
        (context.Evaluation.Status == EmployeeEvaluationStatus.SupervisorReview ||
            context.Evaluation.Status == EmployeeEvaluationStatus.Assigned && !context.Revision.Definition().RequiresSelfAssessment);

    private async Task<SupervisorSubmissionView[]> ReadSubmissionsAsync(ReviewContext context, SupervisorReview? review, CancellationToken ct)
    {
        if (review is null || review.SubmissionNumber == 0) return [];
        return (await reviews.SubmissionsAsync(context.Actor.CompanyId, review.Id, ct)).Select(x => new SupervisorSubmissionView(
            x.Number, DateTime.SpecifyKind(x.SubmittedAtUtc, DateTimeKind.Utc), x.Content(), x.Score(), x.Goals())).ToArray();
    }

    private void Record(ReviewContext context, string action, string? reason = null) =>
        evaluations.Add(new PerformanceLifecycleEvent(context.Actor.CompanyId, context.Period.Id, context.Evaluation.Id,
            action, context.Actor.UserId, clock.GetUtcNow(), reason));

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !supplied.SequenceEqual(current))
            throw new InvalidOperationException("The supervisor review changed. Reload and try again.");
    }

    private sealed record ReviewContext(PerformanceActor Actor, EmployeeEvaluation Evaluation, EvaluationPeriod Period,
        EvaluationTemplateRevision Revision);
}
