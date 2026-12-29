using System.Text.Json;

namespace Performance.Domain;

public enum SupervisorReviewStatus { Draft = 1, Submitted, Returned, Resubmitted }
public enum PersonnelRecommendationType { Promotion = 1, Regularization }
public sealed record SupervisorCriterion(int Category, int Criterion, decimal? Rating, bool NotApplicable, string? ExclusionReason, string? Remarks);
public sealed record SupervisorReviewContent(SupervisorCriterion[] Criteria, string? Feedback, string? Recommendations,
    PersonnelRecommendationType? PersonnelRecommendation = null)
{
    public void Validate(EvaluationTemplateRevision revision, bool submitting)
    {
        var template = revision.Definition();
        var levels = revision.Ratings().Levels.Select(x => x.Value).ToHashSet();
        if (Criteria is null || Feedback?.Length > 4000 || Recommendations?.Length > 4000 ||
            Criteria.Any(x => x is null || x.Category < 0 || x.Category >= template.Categories.Length ||
                x.Criterion < 0 || x.Criterion >= template.Categories[x.Category].Criteria.Length ||
                x.Remarks?.Length > 2000 || x.ExclusionReason?.Length > 2000 ||
                x.Rating is decimal value && !levels.Contains(value) ||
                x.NotApplicable && (x.Rating.HasValue || string.IsNullOrWhiteSpace(x.ExclusionReason))) ||
            Criteria.Select(x => (x.Category, x.Criterion)).Distinct().Count() != Criteria.Length)
            throw new ArgumentException("Check criterion ratings, remarks, and reasons for exclusions.");
        if (!submitting) return;
        if (string.IsNullOrWhiteSpace(Feedback)) throw new ArgumentException("Provide supervisor feedback.");
        if (PersonnelRecommendation.HasValue &&
            (!Enum.IsDefined(PersonnelRecommendation.Value) || string.IsNullOrWhiteSpace(Recommendations)))
            throw new ArgumentException("Describe the selected personnel recommendation.");
        foreach (var x in Criteria)
        {
            var criterion = template.Categories[x.Category].Criteria[x.Criterion];
            if (!x.NotApplicable && criterion.RequiresRemarks && string.IsNullOrWhiteSpace(x.Remarks))
                throw new ArgumentException($"Provide supervisor remarks for {criterion.Name}.");
        }
    }
}

public sealed class SupervisorReview
{
    private SupervisorReview() { }
    public SupervisorReview(EmployeeEvaluation evaluation)
    {
        CompanyId = evaluation.CompanyId;
        EvaluationId = evaluation.Id;
        PeriodId = evaluation.PeriodId;
        ReviewerEmployeeId = evaluation.ReviewerEmployeeId;
        ReviewerRevision = evaluation.ReviewerRevision;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid EvaluationId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid ReviewerEmployeeId { get; private set; }
    public int ReviewerRevision { get; private set; }
    public SupervisorReviewStatus Status { get; private set; } = SupervisorReviewStatus.Draft;
    public int SubmissionNumber { get; private set; }
    public string? ContentJson { get; private set; }
    public string? ReturnReason { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public bool IsSubmitted => Status is SupervisorReviewStatus.Submitted or SupervisorReviewStatus.Resubmitted;
    public SupervisorReviewContent? Content() => ContentJson is null ? null : JsonSerializer.Deserialize<SupervisorReviewContent>(ContentJson);

    public void Save(SupervisorReviewContent content)
    {
        if (IsSubmitted) throw new InvalidOperationException("The submitted supervisor review is locked.");
        ContentJson = JsonSerializer.Serialize(content);
    }

    public SupervisorReviewSubmission Submit(EvaluationScore score, SubmittedGoalProgress[] goals, Guid actor, DateTimeOffset now)
    {
        if (IsSubmitted || ContentJson is null) throw new InvalidOperationException("Save a review draft before submitting.");
        SubmissionNumber++;
        Status = SubmissionNumber == 1 ? SupervisorReviewStatus.Submitted : SupervisorReviewStatus.Resubmitted;
        ReturnReason = null;
        return new(this, score, goals, actor, now);
    }

    public void Return(string reason)
    {
        if (!IsSubmitted) throw new InvalidOperationException("Only submitted reviews can be returned.");
        ReturnReason = PerformanceLifecycleEvent.RequiredReason(reason);
        Status = SupervisorReviewStatus.Returned;
    }
}

public sealed class SupervisorReviewSubmission
{
    private SupervisorReviewSubmission() { }
    internal SupervisorReviewSubmission(SupervisorReview review, EvaluationScore score, SubmittedGoalProgress[] goals, Guid actor, DateTimeOffset now)
    {
        CompanyId = review.CompanyId;
        ReviewId = review.Id;
        Number = review.SubmissionNumber;
        ContentJson = review.ContentJson!;
        ScoreJson = JsonSerializer.Serialize(score);
        GoalProgressJson = JsonSerializer.Serialize(goals);
        SubmittedByUserId = actor;
        SubmittedAtUtc = now.UtcDateTime;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid ReviewId { get; private set; }
    public int Number { get; private set; }
    public string ContentJson { get; private set; } = "";
    public string ScoreJson { get; private set; } = "";
    public string GoalProgressJson { get; private set; } = "";
    public Guid SubmittedByUserId { get; private set; }
    public DateTime SubmittedAtUtc { get; private set; }
    public SupervisorReviewContent Content() => JsonSerializer.Deserialize<SupervisorReviewContent>(ContentJson)!;
    public EvaluationScore Score() => JsonSerializer.Deserialize<EvaluationScore>(ScoreJson)!;
    public SubmittedGoalProgress[] Goals() => JsonSerializer.Deserialize<SubmittedGoalProgress[]>(GoalProgressJson)!;
}
