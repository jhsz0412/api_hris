namespace Approvals.Domain;

public sealed class ApprovalRequest : ICompanyApprovalRecord
{
    private readonly List<ApprovalRequestLevel> levels = [];
    private ApprovalRequest() { }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid ApplicationTypeId { get; private init; }
    public Guid SourceRecordId { get; private init; }
    public Guid SubmissionKey { get; private init; }
    public Guid ApplicantEmployeeId { get; private init; }
    public Guid WorkflowId { get; private init; }
    public int WorkflowVersion { get; private init; }
    public ApprovalMode ApprovalModeSnapshot { get; private init; }
    public ApprovalRequestStatus Status { get; private set; } = ApprovalRequestStatus.Pending;
    public DateTime SubmittedAtUtc { get; private init; }
    public DateTime? CompletedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    // Force a request-row update for every decision, including partially approved levels.
    public int DecisionCount { get; private set; }
    public IReadOnlyList<ApprovalRequestLevel> Levels => levels.AsReadOnly();

    // Submission supplies the selected workflow and current company employment facts.
    public static ApprovalRequest SnapshotSubmission(ApprovalApplicationType applicationType,
        IEnumerable<ApprovalWorkflow> workflows, Guid sourceRecordId, Guid submissionKey, ApprovalEmployment applicant,
        IReadOnlyDictionary<Guid, ApprovalEmployment> employments, DateTime submittedAtUtc, TimeZoneInfo companyTimeZone,
        bool requireIndependentApproval = false)
    {
        var workflow = ApprovalWorkflowSelection.Resolve(workflows, applicationType, applicant, submittedAtUtc, companyTimeZone);
        ApprovalRules.Id(applicant.PersonId, nameof(applicant.PersonId));
        workflow.EnsureComplete();
        if (applicationType.Code == ApprovalApplicationType.PerformanceEvaluation && workflow.Levels.Any(x => x.AllowSelfApproval))
            throw new InvalidOperationException("Performance evaluation workflows must disable self-approval at every level.");
        if (requireIndependentApproval && workflow.Levels.Any(x => x.AllowSelfApproval))
            throw new InvalidOperationException("The source requires every workflow level to disable self-approval.");
        var request = new ApprovalRequest
        {
            CompanyId = workflow.CompanyId, ApplicationTypeId = workflow.ApplicationTypeId,
            SourceRecordId = ApprovalRules.Id(sourceRecordId, nameof(sourceRecordId)),
            SubmissionKey = ApprovalRules.Id(submissionKey, nameof(submissionKey)),
            ApplicantEmployeeId = ApprovalRules.Id(applicant.EmployeeId, nameof(applicant.EmployeeId)),
            WorkflowId = workflow.Id, WorkflowVersion = workflow.Version, ApprovalModeSnapshot = workflow.ApprovalMode,
            SubmittedAtUtc = submittedAtUtc
        };
        foreach (var level in workflow.Levels.OrderBy(x => x.LevelNumber))
        {
            var snapshot = new ApprovalRequestLevel(request, level, ResolveApprovers(level, applicant, employments));
            if (workflow.ApprovalMode == ApprovalMode.Parallel || level.LevelNumber == 1) snapshot.Activate();
            request.levels.Add(snapshot);
        }
        return request;
    }

    public static IReadOnlyList<Guid> ResolveApprovers(ApprovalWorkflowLevel level, ApprovalEmployment applicant,
        IReadOnlyDictionary<Guid, ApprovalEmployment> employments)
    {
        var ids = new List<Guid>();
        foreach (var assignment in level.Approvers)
        {
            var id = assignment.ApproverEmployeeId;
            if (!employments.TryGetValue(id, out var employment) || employment.EmployeeId != id ||
                employment.CompanyId != applicant.CompanyId || employment.PersonId == Guid.Empty)
                throw new InvalidOperationException($"Approval level {level.LevelNumber} has a missing or invalid approver.");
            if (!level.AllowSelfApproval && (id == applicant.EmployeeId || employment.PersonId == applicant.PersonId))
                continue;
            if (!employment.IsEligible)
                throw new InvalidOperationException($"Approval level {level.LevelNumber} has an ineligible approver.");
            ids.Add(id);
        }
        if (ids.Count == 0) throw new InvalidOperationException($"Approval level {level.LevelNumber} has no eligible approvers.");
        return ids;
    }

    public void RecordDecision(Guid taskId, Guid actorEmployeeId, ApprovalDecision decision, DateTime nowUtc, string? comment = null)
    {
        comment = ApprovalTask.NormalizeDecisionComment(decision, comment);
        ApprovalRules.Utc(nowUtc);
        if (nowUtc < SubmittedAtUtc) throw new ArgumentException("A decision cannot predate submission.");
        if (Status != ApprovalRequestStatus.Pending) throw new InvalidOperationException("The approval request is complete.");

        var level = levels.SingleOrDefault(x => x.Tasks.Any(t => t.Id == taskId));
        if (level is null) throw new InvalidOperationException("The approval task does not belong to this request.");
        level.RecordDecision(taskId, actorEmployeeId, decision, nowUtc, comment);
        DecisionCount++;

        if (decision == ApprovalDecision.Reject)
        {
            foreach (var remaining in levels) remaining.Close();
            Status = ApprovalRequestStatus.Rejected;
        }
        else if (levels.All(x => x.Status == ApprovalLevelStatus.Approved))
        {
            Status = ApprovalRequestStatus.Approved;
        }
        else if (ApprovalModeSnapshot == ApprovalMode.Sequential && level.Status == ApprovalLevelStatus.Approved)
        {
            levels.Single(x => x.LevelNumber == level.LevelNumber + 1).Activate();
        }

        if (Status != ApprovalRequestStatus.Pending) CompletedAtUtc = nowUtc;
    }

    public void Cancel(DateTime nowUtc)
    {
        ApprovalRules.Utc(nowUtc);
        if (nowUtc < SubmittedAtUtc) throw new ArgumentException("Cancellation cannot predate submission.");
        if (Status != ApprovalRequestStatus.Pending) throw new InvalidOperationException("Only pending approval requests can be cancelled.");
        foreach (var level in levels) level.Close();
        Status = ApprovalRequestStatus.Cancelled;
        CompletedAtUtc = nowUtc;
    }
}

public sealed class ApprovalRequestLevel : ICompanyApprovalRecord
{
    private readonly List<ApprovalTask> tasks = [];
    private ApprovalRequestLevel() { }

    internal ApprovalRequestLevel(ApprovalRequest request, ApprovalWorkflowLevel level, IReadOnlyList<Guid> approvers)
    {
        RequestId = request.Id;
        CompanyId = request.CompanyId;
        LevelNumber = level.LevelNumber;
        NameSnapshot = level.Name;
        CompletionRuleSnapshot = level.CompletionRule;
        AllowSelfApprovalSnapshot = level.AllowSelfApproval;
        tasks.AddRange(approvers.Select(id => new ApprovalTask(this, id)));
    }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid CompanyId { get; private init; }
    public Guid RequestId { get; private init; }
    public int LevelNumber { get; private init; }
    public string NameSnapshot { get; private init; } = null!;
    public ApprovalCompletionRule CompletionRuleSnapshot { get; private init; }
    public bool AllowSelfApprovalSnapshot { get; private init; }
    public ApprovalLevelStatus Status { get; private set; } = ApprovalLevelStatus.Waiting;
    public IReadOnlyList<ApprovalTask> Tasks => tasks.AsReadOnly();

    internal void Activate()
    {
        Status = ApprovalLevelStatus.Active;
        foreach (var task in tasks) task.Activate();
    }

    internal void RecordDecision(Guid taskId, Guid actorEmployeeId, ApprovalDecision decision, DateTime nowUtc, string? comment)
    {
        if (Status != ApprovalLevelStatus.Active) throw new InvalidOperationException("The approval level is not active.");
        var task = tasks.Single(x => x.Id == taskId);
        task.RecordDecision(actorEmployeeId, decision, nowUtc, comment);
        if (decision == ApprovalDecision.Reject)
        {
            Status = ApprovalLevelStatus.Rejected;
        }
        else if (CompletionRuleSnapshot == ApprovalCompletionRule.AnyOne || tasks.All(x => x.Status == ApprovalTaskStatus.Approved))
        {
            Status = ApprovalLevelStatus.Approved;
        }
        if (Status != ApprovalLevelStatus.Active)
            foreach (var remaining in tasks) remaining.Close();
    }

    internal void Close()
    {
        if (Status is not (ApprovalLevelStatus.Waiting or ApprovalLevelStatus.Active)) return;
        Status = ApprovalLevelStatus.Closed;
        foreach (var task in tasks) task.Close();
    }
}

public sealed class ApprovalTask : ICompanyApprovalRecord
{
    private ApprovalTask() { }

    internal ApprovalTask(ApprovalRequestLevel level, Guid employeeId)
    {
        RequestLevelId = level.Id;
        CompanyId = level.CompanyId;
        ApproverEmployeeId = employeeId;
    }

    public Guid Id { get; private init; } = Guid.NewGuid();
    public Guid RequestLevelId { get; private init; }
    public Guid CompanyId { get; private init; }
    public Guid ApproverEmployeeId { get; private init; }
    public ApprovalTaskStatus Status { get; private set; } = ApprovalTaskStatus.Waiting;
    public DateTime? DecisionAtUtc { get; private set; }
    public string? Comment { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    internal void Activate() => Status = ApprovalTaskStatus.Pending;

    internal void RecordDecision(Guid actorEmployeeId, ApprovalDecision decision, DateTime nowUtc, string? comment)
    {
        if (actorEmployeeId != ApproverEmployeeId) throw new UnauthorizedAccessException("The task belongs to another approver.");
        if (Status != ApprovalTaskStatus.Pending) throw new InvalidOperationException("The approval task is not pending.");
        Comment = comment;
        DecisionAtUtc = nowUtc;
        Status = decision == ApprovalDecision.Approve ? ApprovalTaskStatus.Approved : ApprovalTaskStatus.Rejected;
    }

    public static string? NormalizeDecisionComment(ApprovalDecision decision, string? comment)
    {
        ApprovalRules.Defined(decision);
        if (!string.IsNullOrWhiteSpace(comment)) return ApprovalRules.Text(comment, 1000, nameof(comment));
        if (decision == ApprovalDecision.Reject) throw new ArgumentException("A rejection comment is required.", nameof(comment));
        return null;
    }

    internal void Close()
    {
        if (Status is ApprovalTaskStatus.Waiting or ApprovalTaskStatus.Pending) Status = ApprovalTaskStatus.Closed;
    }
}
