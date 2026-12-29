using System.Text.Json;

namespace Performance.Domain;

public enum SelfAssessmentStatus { Draft = 1, Submitted, Returned }
public sealed record AssessmentRating(int Category, int Criterion, decimal? Rating, string? Remarks);
public sealed record AssessmentDocument(Guid DocumentId, Guid VersionId);
public sealed record SelfAssessmentContent(string? Accomplishments, string? Challenges, string? Strengths, string? DevelopmentNeeds,
    AssessmentRating[] Ratings, AssessmentDocument[] Documents)
{
    public void Validate(EvaluationTemplateRevision revision, bool submitting)
    {
        var definition = revision.Definition();
        var permitted = revision.Ratings().Levels.Select(x => x.Value).ToHashSet();
        if (new[] { Accomplishments, Challenges, Strengths, DevelopmentNeeds }.Any(x => x?.Length > 4000) ||
            Ratings is null || Documents is null || Documents.Length > 10 ||
            Documents.Any(x => x is null || x.DocumentId == Guid.Empty || x.VersionId == Guid.Empty) ||
            Documents.Distinct().Count() != Documents.Length)
            throw new ArgumentException("Check narrative lengths and select up to ten distinct evidence versions.");
        if (Ratings.Any(x => x is null || x.Category < 0 || x.Category >= definition.Categories.Length ||
            x.Criterion < 0 || x.Criterion >= definition.Categories[x.Category].Criteria.Length || x.Remarks?.Length > 2000 ||
            x.Rating is decimal rating && !permitted.Contains(rating)))
            throw new ArgumentException("Use valid criteria and ratings from the evaluation template.");
        if (Ratings.Select(x => (x.Category, x.Criterion)).Distinct().Count() != Ratings.Length)
            throw new ArgumentException("Provide one response per criterion.");
        if (!submitting) return;
        if (string.IsNullOrWhiteSpace(Accomplishments)) throw new ArgumentException("Describe your accomplishments before submitting.");
        var supplied = Ratings.ToDictionary(x => (x.Category, x.Criterion));
        for (var category = 0; category < definition.Categories.Length; category++)
        {
            var criteria = definition.Categories[category].Criteria;
            for (var index = 0; index < criteria.Length; index++)
            {
                supplied.TryGetValue((category, index), out var value);
                if (definition.RequiresSelfAssessment && value?.Rating is null)
                    throw new ArgumentException($"Provide a self-rating for {criteria[index].Name}.");
                if (criteria[index].RequiresRemarks && string.IsNullOrWhiteSpace(value?.Remarks))
                    throw new ArgumentException($"Provide remarks for {criteria[index].Name}.");
            }
        }
    }
}

public sealed record SubmittedGoalProgress(Guid GoalId, string Title, decimal? Actual, decimal? Attainment, string? Remarks);

public sealed class SelfAssessment
{
    private SelfAssessment() { }
    public SelfAssessment(EmployeeEvaluation evaluation, EvaluationTemplateRevision revision, SelfAssessmentContent content)
    {
        CompanyId = evaluation.CompanyId;
        PeriodId = evaluation.PeriodId;
        EvaluationId = evaluation.Id;
        SaveDraft(revision, content);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid EvaluationId { get; private set; }
    public SelfAssessmentStatus Status { get; private set; } = SelfAssessmentStatus.Draft;
    public int SubmissionNumber { get; private set; }
    public string ContentJson { get; private set; } = "";
    public string? ReturnReason { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public SelfAssessmentContent Content() => JsonSerializer.Deserialize<SelfAssessmentContent>(ContentJson)!;

    public void SaveDraft(EvaluationTemplateRevision revision, SelfAssessmentContent content)
    {
        if (Status == SelfAssessmentStatus.Submitted)
            throw new InvalidOperationException("The submitted assessment is locked until it is returned.");
        content.Validate(revision, false);
        ContentJson = JsonSerializer.Serialize(content);
    }

    public SelfAssessmentSubmission Submit(EvaluationTemplateRevision revision, SubmittedGoalProgress[] goals, Guid user, DateTimeOffset now)
    {
        if (Status == SelfAssessmentStatus.Submitted) throw new InvalidOperationException("The self-assessment is already submitted.");
        Content().Validate(revision, true);
        SubmissionNumber++;
        Status = SelfAssessmentStatus.Submitted;
        ReturnReason = null;
        return new(this, goals, user, now);
    }

    public void Return(string reason)
    {
        if (Status != SelfAssessmentStatus.Submitted) throw new InvalidOperationException("Only submitted assessments can be returned.");
        ReturnReason = PerformanceLifecycleEvent.RequiredReason(reason);
        Status = SelfAssessmentStatus.Returned;
    }
}

public sealed class SelfAssessmentSubmission
{
    private SelfAssessmentSubmission() { }
    internal SelfAssessmentSubmission(SelfAssessment assessment, SubmittedGoalProgress[] goals, Guid actor, DateTimeOffset now)
    {
        CompanyId = assessment.CompanyId;
        AssessmentId = assessment.Id;
        Number = assessment.SubmissionNumber;
        ContentJson = assessment.ContentJson;
        GoalProgressJson = JsonSerializer.Serialize(goals);
        SubmittedByUserId = actor;
        SubmittedAtUtc = now.UtcDateTime;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid AssessmentId { get; private set; }
    public int Number { get; private set; }
    public string ContentJson { get; private set; } = "";
    public string GoalProgressJson { get; private set; } = "";
    public Guid SubmittedByUserId { get; private set; }
    public DateTime SubmittedAtUtc { get; private set; }
    public SelfAssessmentContent Content() => JsonSerializer.Deserialize<SelfAssessmentContent>(ContentJson)!;
    public SubmittedGoalProgress[] GoalProgress() => JsonSerializer.Deserialize<SubmittedGoalProgress[]>(GoalProgressJson)!;
}
