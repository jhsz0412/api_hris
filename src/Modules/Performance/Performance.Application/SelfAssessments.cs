using System.Text.Json;
using Performance.Domain;

namespace Performance.Application;

public interface ISelfAssessments
{
    Task<SelfAssessment?> FindAsync(Guid company, Guid evaluation, CancellationToken ct);
    Task<SelfAssessmentSubmission[]> SubmissionsAsync(Guid company, Guid assessment, CancellationToken ct);
    void Add(SelfAssessment assessment);
    void Add(SelfAssessmentSubmission submission);
}

public sealed record SelfAssessmentInput(SelfAssessmentContent Content, byte[]? RowVersion, bool Submit);
public sealed record SelfAssessmentReturn(byte[] RowVersion, string Reason);
public sealed record SelfAssessmentVersionView(int Number, DateTime SubmittedAtUtc, SelfAssessmentContent Content,
    SubmittedGoalProgress[] GoalProgress);
public sealed record OwnSelfAssessmentView(SelfAssessmentStatus? Status, byte[]? RowVersion, SelfAssessmentContent? Content,
    SelfAssessmentVersionView[] History, string? ReturnReason, DateOnly Today, DateOnly Deadline, bool Editable,
    EvaluationTemplateDefinition Template, RatingLevel[] Levels, PerformanceEvidence[] Evidence);
public sealed record ReviewerSelfAssessmentView(SelfAssessmentStatus? Status, byte[]? RowVersion,
    SelfAssessmentVersionView[] History, string? ReturnReason, bool AssignedReviewer, bool CanReturn);

public sealed class SelfAssessmentService(ISelfAssessments assessments, IPerformanceEvaluations evaluations, IPerformanceGoals goals,
    IPerformanceAccess access, IPerformanceDirectory directory, IPerformanceEvidence files, TimeProvider clock)
{
    public async Task<OwnSelfAssessmentView> OwnAsync(Guid id, CancellationToken ct)
    {
        var context = await LoadOwnAsync(id, false, ct);
        var today = await directory.TodayAsync(context.Actor.CompanyId, ct);
        var documents = await files.ListAsync(context.Evaluation.EmployeeId, true, ct);
        var assessment = await assessments.FindAsync(context.Actor.CompanyId, id, ct);
        var history = await HistoryAsync(context.Actor.CompanyId, assessment, documents, ct);
        return new(assessment?.Status, assessment?.RowVersion, assessment is null ? null : Visible(assessment.Content(), documents),
            history, assessment?.ReturnReason, today, context.Period.Deadlines.SelfAssessment,
            Editable(context.Evaluation, context.Period, today) && assessment?.Status != SelfAssessmentStatus.Submitted,
            context.Revision.Definition(), context.Revision.Ratings().Levels, documents);
    }

    public async Task<Guid> SaveAsync(Guid id, SelfAssessmentInput input, CancellationToken ct)
    {
        var context = await LoadOwnAsync(id, true, ct);
        ArgumentNullException.ThrowIfNull(input.Content);
        var assessment = await assessments.FindAsync(context.Actor.CompanyId, id, ct);
        if (input.Submit && assessment?.Status == SelfAssessmentStatus.Submitted &&
            assessment.ContentJson == JsonSerializer.Serialize(input.Content))
            return assessment.Id;
        if (!Editable(context.Evaluation, context.Period, await directory.TodayAsync(context.Actor.CompanyId, ct)))
            throw new InvalidOperationException("This evaluation is outside the self-assessment window.");
        if (assessment is not null) CheckVersion(assessment.RowVersion, input.RowVersion);
        input.Content.Validate(context.Revision, input.Submit);
        if (input.Content.Documents.Length > 0)
        {
            var available = await files.ListAsync(context.Evaluation.EmployeeId, true, ct);
            if (input.Content.Documents.Any(x => !available.Any(y => y.DocumentId == x.DocumentId && y.VersionId == x.VersionId)))
                throw new ArgumentException("Select evidence available to you in Employee Files.");
        }
        if (assessment is null)
        {
            assessment = new(context.Evaluation, context.Revision, input.Content);
            assessments.Add(assessment);
        }
        else assessment.SaveDraft(context.Revision, input.Content);
        if (input.Submit)
        {
            var progress = (await goals.ListAsync(context.Actor.CompanyId, id, ct))
                .Where(x => x.Status is PerformanceGoalStatus.Agreed or PerformanceGoalStatus.InProgress or
                    PerformanceGoalStatus.Achieved or PerformanceGoalStatus.NotAchieved)
                .Select(x => new SubmittedGoalProgress(x.Id, x.Target.Title, x.Actual, x.Attainment(), x.Remarks)).ToArray();
            context.Evaluation.CompleteSelfAssessment();
            assessments.Add(assessment.Submit(context.Revision, progress, context.Actor.UserId, clock.GetUtcNow()));
        }
        else context.Evaluation.ChangeSelfAssessment();
        Record(context.Actor, context.Evaluation, input.Submit ? "Self-assessment submitted" : "Self-assessment draft saved");
        await evaluations.SaveAsync(ct);
        return assessment.Id;
    }

    public async Task<ReviewerSelfAssessmentView> ReviewerAsync(Guid id, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsRead, false);
        var evaluation = await FindAsync(actor, id, ct);
        var assigned = actor.EmployeeId == evaluation.ReviewerEmployeeId;
        if (!actor.CompanyWide && !assigned) throw new KeyNotFoundException();
        var assessment = await assessments.FindAsync(actor.CompanyId, id, ct);
        if (assessment is null || assessment.SubmissionNumber == 0)
            return new(null, null, [], null, assigned, false);
        var documents = await files.ListAsync(evaluation.EmployeeId, false, ct);
        var history = await HistoryAsync(actor.CompanyId, assessment, documents, ct);
        return new(assessment.Status, assessment.RowVersion, history, assessment.ReturnReason, assigned,
            assessment.Status == SelfAssessmentStatus.Submitted && evaluation.Status == EmployeeEvaluationStatus.SupervisorReview);
    }

    public async Task<Guid> ReturnAsync(Guid id, SelfAssessmentReturn input, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.EvaluationsRead, true);
        var evaluation = await FindAsync(actor, id, ct);
        if (actor.EmployeeId == evaluation.EmployeeId) throw new UnauthorizedAccessException();
        if (actor.EmployeeId != evaluation.ReviewerEmployeeId)
        {
            if (!actor.CompanyWide) throw new KeyNotFoundException();
            access.Require(PerformancePermissions.EvaluationsManage, true);
        }
        var assessment = await assessments.FindAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();
        CheckVersion(assessment.RowVersion, input.RowVersion);
        var period = await evaluations.PeriodAsync(actor.CompanyId, evaluation.PeriodId, ct) ?? throw new KeyNotFoundException();
        period.EnsureActive();
        assessment.Return(input.Reason);
        evaluation.ReturnSelfAssessment();
        Record(actor, evaluation, "Self-assessment returned", assessment.ReturnReason);
        await evaluations.SaveAsync(ct);
        return assessment.Id;
    }

    private async Task<OwnContext> LoadOwnAsync(Guid id, bool write, CancellationToken ct)
    {
        var actor = access.Require(PerformancePermissions.Own, write);
        var evaluation = await FindAsync(actor, id, ct);
        if (actor.EmployeeId != evaluation.EmployeeId) throw new KeyNotFoundException();
        var period = await evaluations.PeriodAsync(actor.CompanyId, evaluation.PeriodId, ct) ?? throw new KeyNotFoundException();
        var revision = await evaluations.RevisionAsync(actor.CompanyId, evaluation.TemplateRevisionId, false, ct) ?? throw new KeyNotFoundException();
        return new(actor, evaluation, period, revision);
    }

    private async Task<EmployeeEvaluation> FindAsync(PerformanceActor actor, Guid id, CancellationToken ct) =>
        await evaluations.EvaluationAsync(actor.CompanyId, id, ct) ?? throw new KeyNotFoundException();

    private async Task<SelfAssessmentVersionView[]> HistoryAsync(Guid company, SelfAssessment? assessment,
        PerformanceEvidence[] evidence, CancellationToken ct)
    {
        if (assessment is null || assessment.SubmissionNumber == 0) return [];
        return (await assessments.SubmissionsAsync(company, assessment.Id, ct)).Select(x => new SelfAssessmentVersionView(
            x.Number, DateTime.SpecifyKind(x.SubmittedAtUtc, DateTimeKind.Utc), Visible(x.Content(), evidence), x.GoalProgress())).ToArray();
    }

    private static SelfAssessmentContent Visible(SelfAssessmentContent content, PerformanceEvidence[] evidence) => content with
    {
        Documents = content.Documents.Where(x => evidence.Any(y => y.DocumentId == x.DocumentId && y.VersionId == x.VersionId)).ToArray()
    };

    private static bool Editable(EmployeeEvaluation evaluation, EvaluationPeriod period, DateOnly today) =>
        evaluation.Status == EmployeeEvaluationStatus.Assigned &&
        period.Status is EvaluationPeriodStatus.Open or EvaluationPeriodStatus.InReview && today <= period.Deadlines.SelfAssessment;

    private void Record(PerformanceActor actor, EmployeeEvaluation evaluation, string action, string? reason = null) =>
        evaluations.Add(new PerformanceLifecycleEvent(actor.CompanyId, evaluation.PeriodId, evaluation.Id,
            action, actor.UserId, clock.GetUtcNow(), reason));

    private static void CheckVersion(byte[] current, byte[]? supplied)
    {
        if (supplied is null || !supplied.SequenceEqual(current))
            throw new InvalidOperationException("The assessment changed. Reload and try again.");
    }

    private sealed record OwnContext(PerformanceActor Actor, EmployeeEvaluation Evaluation, EvaluationPeriod Period, EvaluationTemplateRevision Revision);
}
