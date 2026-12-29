using Performance.Domain;

namespace Performance.Application;

public interface IFinalEvaluations
{
    Task<FinalEvaluationResult[]> ResultsAsync(Guid company, Guid evaluation, bool releasedOnly, CancellationToken ct);
    Task<FinalEvaluationResult?> FindAsync(Guid company, Guid result, bool track, CancellationToken ct);
    Task<PerformanceChoice[]> FinalizedChoicesAsync(Guid company, Guid employee, bool releasedOnly, CancellationToken ct);
    Task<(Guid Company, Guid Result)[]> DueAsync(DateTime now, CancellationToken ct);
    void Add(FinalEvaluationResult result);
}

public sealed record FinalReviewInput(byte[] EvaluationVersion, decimal? Adjustment, string? AdjustmentReason, string? Comments, string? AmendmentReason);
public sealed record FinalReviewCommand(string Action, byte[] RowVersion, string? Reason);
public sealed record FinalAcknowledgment(byte[] RowVersion, bool Disagreed, string? Comment);
public sealed record ReleasedEvaluationView(Guid Id, int Version, decimal Rating, string Classification, string? Comments,
    DateTime ReleasedAtUtc, DateTime? AcknowledgedAtUtc, bool? Disagreed, string? AcknowledgmentComment, bool CanAcknowledge, byte[] RowVersion);
public sealed record FinalResultView(Guid Id, int Version, PerformanceResultStatus Status, decimal SupervisorRating, decimal Rating,
    string Classification, string? Comments, string? AdjustmentReason, string? AmendmentReason, Guid? ApprovalId,
    string? ApprovalMessage, string? ReturnReason, bool ReturnPending, bool? Disagreed, string? AcknowledgmentComment, byte[] RowVersion);
public sealed record FinalReviewView(EmployeeEvaluationStatus Status, byte[] EvaluationVersion, bool RequiresApproval, bool RequiresComments,
    DateOnly Deadline, RatingLevel[] Levels, EvaluationScore? SupervisorScore, bool CanStart, bool CanAmend, FinalResultView[] Versions);

public sealed class FinalEvaluationService(IFinalEvaluations results, IPerformanceEvaluations evaluations, ISupervisorReviews supervisor,
    IPerformanceDirectory directory, IPerformanceAccess access, PerformanceApprovalProcessor approvals, TimeProvider clock)
{
    public async Task<FinalReviewView> ReadAsync(Guid id, CancellationToken ct)
    {
        var context = await LoadAsync(id, false, ct);
        RequireIndependent(context);
        var submitted = await LatestSupervisorAsync(context, ct);
        var deadline = context.Period.Deadlines.FinalReview;
        var today = await directory.TodayAsync(context.Actor.CompanyId, ct);
        var definition = context.Revision.Definition();
        var versions = await results.ResultsAsync(context.Actor.CompanyId, id, false, ct);
        var independent = !IsConflicted(context);
        return new(context.Evaluation.Status, context.Evaluation.RowVersion, definition.RequiresCentralApproval, definition.RequiresFinalReview,
            deadline, context.Revision.Ratings().Levels, submitted?.Score(),
            independent && (today <= deadline || context.Evaluation.ReleasedVersion > 0) &&
                context.Evaluation.Status == EmployeeEvaluationStatus.FinalReview && submitted is not null,
            independent && AmendmentAvailable(context.Evaluation.Status) && submitted is not null,
            versions.Select(x => new FinalResultView(x.Id, x.Version, x.Status, x.SupervisorRating, x.Rating, x.Classification,
                x.Comments, x.AdjustmentReason, x.AmendmentReason, x.ApprovalId, x.ApprovalMessage, x.ReturnReason,
                x.ReturnRequestedByUserId.HasValue && x.Pending, x.Disagreed, x.AcknowledgmentComment, x.RowVersion)).ToArray());
    }

    public async Task<Guid> StartAsync(Guid id, FinalReviewInput input, CancellationToken ct)
    {
        var context = await LoadAsync(id, true, ct);
        RequireIndependent(context);
        CheckVersion(context.Evaluation.RowVersion, input.EvaluationVersion);
        var amendment = AmendmentAvailable(context.Evaluation.Status);
        if (amendment && string.IsNullOrWhiteSpace(input.AmendmentReason))
            throw new ArgumentException("Provide a reason for the versioned amendment.");
        if (!amendment)
        {
            var today = await directory.TodayAsync(context.Actor.CompanyId, ct);
            if (today > context.Period.Deadlines.FinalReview && context.Evaluation.ReleasedVersion == 0)
                throw new InvalidOperationException("Extend the final review deadline before finalizing.");
        }
        var submitted = await LatestSupervisorAsync(context, ct)
            ?? throw new InvalidOperationException("A submitted supervisor review is required.");
        var result = new FinalEvaluationResult(context.Evaluation, submitted, context.Revision, input.Adjustment,
            input.AdjustmentReason, input.Comments, amendment ? input.AmendmentReason : null, context.Actor.UserId, clock.GetUtcNow());
        results.Add(result);
        Record(context.Actor, context.Evaluation, result.Pending ? "Final approval requested" : "Evaluation finalized",
            result.AmendmentReason ?? result.AdjustmentReason);
        await evaluations.SaveAsync(ct);
        if (result.Pending) await approvals.ProcessAsync(context.Actor.CompanyId, result.Id, ct);
        return result.Id;
    }

    public async Task<Guid> CommandAsync(Guid id, Guid resultId, FinalReviewCommand command, CancellationToken ct)
    {
        var context = await LoadAsync(id, true, ct);
        RequireIndependent(context);
        var result = await FindAsync(context.Actor.CompanyId, id, resultId, ct);
        CheckVersion(result.RowVersion, command.RowVersion);
        switch (command.Action)
        {
            case "release":
                result.Release(context.Evaluation, clock.GetUtcNow());
                Record(context.Actor, context.Evaluation, "Evaluation result released");
                break;
            case "complete":
                result.Complete(context.Evaluation);
                Record(context.Actor, context.Evaluation, "Evaluation completed");
                break;
            case "return":
                result.RequestReturn(context.Actor.UserId, command.Reason!, clock.GetUtcNow());
                Record(context.Actor, context.Evaluation, "Final approval return requested", result.ReturnReason);
                break;
            case "retry":
                if (!result.Pending) throw new InvalidOperationException("There is no pending approval to retry.");
                break;
            default:
                throw new ArgumentException("Select a valid final review action.");
        }
        await evaluations.SaveAsync(ct);
        if (command.Action is "return" or "retry") await approvals.ProcessAsync(context.Actor.CompanyId, result.Id, ct);
        return result.Id;
    }

    public async Task<ReleasedEvaluationView[]> ReleasedAsync(Guid id, CancellationToken ct)
    {
        var (actor, evaluation) = await OwnAsync(id, false, ct);
        return (await results.ResultsAsync(actor.CompanyId, id, true, ct)).Select(x => new ReleasedEvaluationView(x.Id, x.Version,
            x.Rating, x.Classification, x.Comments, DateTime.SpecifyKind(x.ReleasedAtUtc!.Value, DateTimeKind.Utc),
            x.AcknowledgedAtUtc, x.Disagreed, x.AcknowledgmentComment,
            x.Status == PerformanceResultStatus.Released && x.Version == evaluation.ReleasedVersion, x.RowVersion)).ToArray();
    }

    public async Task<Guid> AcknowledgeAsync(Guid id, Guid resultId, FinalAcknowledgment input, CancellationToken ct)
    {
        var (actor, evaluation) = await OwnAsync(id, true, ct);
        var result = await FindAsync(actor.CompanyId, id, resultId, ct);
        if (result.ReleasedAtUtc is null) throw new KeyNotFoundException();
        if (result.AcknowledgedAtUtc.HasValue && result.Disagreed == input.Disagreed && result.AcknowledgmentComment == input.Comment?.Trim())
            return result.Id;
        CheckVersion(result.RowVersion, input.RowVersion);
        result.Acknowledge(evaluation, input.Disagreed, input.Comment, clock.GetUtcNow());
        Record(actor, evaluation, input.Disagreed ? "Receipt acknowledged with disagreement" : "Receipt acknowledged");
        await evaluations.SaveAsync(ct);
        return result.Id;
    }

    private async Task<FinalContext> LoadAsync(Guid id, bool write, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.FinalManage, write);
        var evaluation = await evaluations.EvaluationAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        var period = await evaluations.PeriodAsync(actor.CompanyId, evaluation.PeriodId, ct) ?? throw new KeyNotFoundException();
        var revision = await evaluations.RevisionAsync(actor.CompanyId, evaluation.TemplateRevisionId, false, ct) ?? throw new KeyNotFoundException();
        return new(actor, evaluation, period, revision);
    }

    private async Task<(PerformanceActor Actor, EmployeeEvaluation Evaluation)> OwnAsync(Guid id, bool write, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.Own, write);
        var evaluation = await evaluations.EvaluationAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        if (actor.EmployeeId != evaluation.EmployeeId) throw new KeyNotFoundException();
        return (actor, evaluation);
    }

    private async Task<SupervisorReviewSubmission?> LatestSupervisorAsync(FinalContext context, CancellationToken ct)
    {
        var review = await supervisor.FindAsync(context.Actor.CompanyId, context.Evaluation.Id, context.Evaluation.ReviewerRevision, ct);
        return review?.IsSubmitted == true ? (await supervisor.SubmissionsAsync(context.Actor.CompanyId, review.Id, ct)).FirstOrDefault() : null;
    }

    private async Task<FinalEvaluationResult> FindAsync(Guid company, Guid evaluation, Guid id, CancellationToken ct)
    {
        var item = await results.FindAsync(company, id, true, ct);
        if (item?.EvaluationId != evaluation) throw new KeyNotFoundException();
        return item;
    }

    private static bool AmendmentAvailable(EmployeeEvaluationStatus status) =>
        status is EmployeeEvaluationStatus.Finalized or EmployeeEvaluationStatus.Released or EmployeeEvaluationStatus.Acknowledged or EmployeeEvaluationStatus.Completed;

    private static bool IsConflicted(FinalContext context) => context.Actor.EmployeeId == context.Evaluation.EmployeeId ||
        context.Actor.EmployeeId == context.Evaluation.ReviewerEmployeeId;

    private static void RequireIndependent(FinalContext context)
    {
        if (IsConflicted(context)) throw new UnauthorizedAccessException();
    }

    private void Record(PerformanceActor actor, EmployeeEvaluation evaluation, string action, string? reason = null) =>
        evaluations.Add(new PerformanceLifecycleEvent(actor.CompanyId, evaluation.PeriodId, evaluation.Id, action,
            actor.UserId, clock.GetUtcNow(), reason));

    private static void CheckVersion(byte[] current, byte[] supplied)
    {
        if (supplied is null || !supplied.SequenceEqual(current))
            throw new InvalidOperationException("The evaluation changed. Reload and try again.");
    }

    private sealed record FinalContext(PerformanceActor Actor, EmployeeEvaluation Evaluation, EvaluationPeriod Period, EvaluationTemplateRevision Revision);
}
