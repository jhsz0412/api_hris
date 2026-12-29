namespace Performance.Domain;

public enum PerformanceResultStatus { AwaitingApproval = 1, UnderApproval, Returned, Finalized, Released, Acknowledged, Completed }

public sealed class FinalEvaluationResult
{
    private FinalEvaluationResult() { }
    public FinalEvaluationResult(EmployeeEvaluation evaluation, SupervisorReviewSubmission supervisor, EvaluationTemplateRevision template,
        decimal? adjustment, string? adjustmentReason, string? comments, string? amendmentReason, Guid actor, DateTimeOffset now)
    {
        if (evaluation.CompanyId != supervisor.CompanyId || evaluation.CompanyId != template.CompanyId ||
            evaluation.TemplateRevisionId != template.Id)
            throw new ArgumentException("Use the evaluation's own supervisor submission and template revision.");
        var definition = template.Definition();
        var ratings = template.Ratings();
        if (comments?.Length > 4000 || definition.RequiresFinalReview && string.IsNullOrWhiteSpace(comments))
            throw new ArgumentException("Provide final review comments of up to 4,000 characters.");
        var submitted = supervisor.Score();
        var final = adjustment ?? submitted.Rating;
        if (decimal.Round(final, 2) != final || final < ratings.Levels.Min(x => x.Value) || final > ratings.Levels.Max(x => x.Value))
            throw new ArgumentException("The final rating must stay within the frozen scale and use up to two decimal places.");
        if (final != submitted.Rating) AdjustmentReason = PerformanceLifecycleEvent.RequiredReason(adjustmentReason);
        if (amendmentReason is not null) AmendmentReason = PerformanceLifecycleEvent.RequiredReason(amendmentReason);
        evaluation.StartFinalVersion(definition.RequiresCentralApproval, AmendmentReason is not null);
        CompanyId = evaluation.CompanyId;
        PeriodId = evaluation.PeriodId;
        EvaluationId = evaluation.Id;
        EmployeeId = evaluation.EmployeeId;
        Version = evaluation.FinalVersion;
        SupervisorSubmissionId = supervisor.Id;
        SupervisorRating = submitted.Rating;
        Rating = final;
        Classification = EvaluationScoring.Classify(ratings, final);
        Comments = comments?.Trim();
        ReviewedByUserId = actor;
        ReviewedAtUtc = now.UtcDateTime;
        Status = definition.RequiresCentralApproval ? PerformanceResultStatus.AwaitingApproval : PerformanceResultStatus.Finalized;
        if (definition.RequiresCentralApproval)
        {
            SubmissionKey = Guid.NewGuid();
            NextAttemptUtc = now.UtcDateTime;
        }
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid EvaluationId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid SupervisorSubmissionId { get; private set; }
    public int Version { get; private set; }
    public decimal SupervisorRating { get; private set; }
    public decimal Rating { get; private set; }
    public string Classification { get; private set; } = "";
    public string? Comments { get; private set; }
    public string? AdjustmentReason { get; private set; }
    public string? AmendmentReason { get; private set; }
    public Guid ReviewedByUserId { get; private set; }
    public DateTime ReviewedAtUtc { get; private set; }
    public PerformanceResultStatus Status { get; private set; }
    public Guid? SubmissionKey { get; private set; }
    public Guid? ApprovalId { get; private set; }
    public Guid? OutcomeId { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTime? NextAttemptUtc { get; private set; }
    public string? ApprovalMessage { get; private set; }
    public string? ReturnReason { get; private set; }
    public Guid? ReturnRequestedByUserId { get; private set; }
    public DateTime? ReleasedAtUtc { get; private set; }
    public DateTime? AcknowledgedAtUtc { get; private set; }
    public string? AcknowledgmentComment { get; private set; }
    public bool? Disagreed { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public bool Pending => Status is PerformanceResultStatus.AwaitingApproval or PerformanceResultStatus.UnderApproval;

    public void ApprovalReceived(Guid id)
    {
        if (!Pending || ApprovalId.HasValue && ApprovalId != id) throw new InvalidOperationException("Invalid approval receipt.");
        ApprovalId = id;
        Status = PerformanceResultStatus.UnderApproval;
        NextAttemptUtc = null;
        ApprovalMessage = null;
    }

    public void RequestReturn(Guid actor, string reason, DateTimeOffset now)
    {
        if (!Pending) throw new InvalidOperationException("Only a pending approval can be returned.");
        ReturnReason = PerformanceLifecycleEvent.RequiredReason(reason);
        ReturnRequestedByUserId = actor;
        NextAttemptUtc = now.UtcDateTime;
    }

    public void FinishApproval(EmployeeEvaluation evaluation, Guid? request, Guid? outcome, bool approved, string? message)
    {
        if (!Pending || ApprovalId.HasValue && ApprovalId != request) throw new InvalidOperationException("Invalid approval outcome.");
        if (approved && (!request.HasValue || !outcome.HasValue))
            throw new InvalidOperationException("Final approval requires a Centralized Approvals outcome.");
        ApprovalId = request;
        OutcomeId = outcome;
        var finalized = approved && !ReturnRequestedByUserId.HasValue;
        Status = finalized ? PerformanceResultStatus.Finalized : PerformanceResultStatus.Returned;
        ApprovalMessage = message;
        NextAttemptUtc = null;
        evaluation.FinishFinalApproval(Version, finalized);
    }

    public void Retry(DateTimeOffset now)
    {
        if (!Pending) return;
        AttemptCount++;
        NextAttemptUtc = now.UtcDateTime.AddSeconds(Math.Min(600, 15 * (long)AttemptCount));
        ApprovalMessage = "Approval processing will retry.";
    }

    public void Release(EmployeeEvaluation evaluation, DateTimeOffset now)
    {
        if (Status != PerformanceResultStatus.Finalized) throw new InvalidOperationException("Finalize this result before release.");
        evaluation.Release(Version);
        Status = PerformanceResultStatus.Released;
        ReleasedAtUtc = now.UtcDateTime;
    }

    public void Acknowledge(EmployeeEvaluation evaluation, bool disagreed, string? comment, DateTimeOffset now)
    {
        if (Status != PerformanceResultStatus.Released) throw new InvalidOperationException("Only a released result can be acknowledged.");
        if (comment?.Length > 2000) throw new ArgumentException("Acknowledgment comments must be at most 2,000 characters.");
        evaluation.Acknowledge(Version);
        Status = PerformanceResultStatus.Acknowledged;
        AcknowledgmentComment = comment?.Trim();
        Disagreed = disagreed;
        AcknowledgedAtUtc = now.UtcDateTime;
    }

    public void Complete(EmployeeEvaluation evaluation)
    {
        if (Status != PerformanceResultStatus.Acknowledged) throw new InvalidOperationException("Acknowledge the result before completion.");
        evaluation.Complete(Version);
        Status = PerformanceResultStatus.Completed;
    }
}
