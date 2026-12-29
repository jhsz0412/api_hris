namespace Performance.Domain;

public sealed record EvaluationEmploymentSnapshot(Guid EmployeeId, string EmployeeNumber, string EmployeeName,
    Guid DepartmentId, string DepartmentName, Guid PositionId, string PositionName, Guid EmploymentTypeId, string EmploymentTypeName);

public sealed class EmployeeEvaluation
{
    private EmployeeEvaluation() { }
    public EmployeeEvaluation(EvaluationPeriod period, EvaluationTemplateRevision revision, EvaluationEmploymentSnapshot employment,
        Guid reviewerId, string reviewerName, Guid distinctKey)
    {
        if (period.CompanyId != revision.CompanyId || period.TemplateRevisionId != revision.Id)
            throw new ArgumentException("Use the period's selected template revision.");
        CompanyId = period.CompanyId;
        PeriodId = period.Id;
        EmployeeId = employment.EmployeeId;
        Employment = employment;
        TemplateRevisionId = revision.Id;
        ReviewerEmployeeId = reviewerId;
        ReviewerName = reviewerName;
        DistinctKey = distinctKey;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid TemplateRevisionId { get; private set; }
    public EvaluationEmploymentSnapshot Employment { get; private set; } = null!;
    public Guid ReviewerEmployeeId { get; private set; }
    public string ReviewerName { get; private set; } = "";
    public Guid DistinctKey { get; private set; }
    public EmployeeEvaluationStatus Status { get; private set; } = EmployeeEvaluationStatus.Assigned;
    public int GoalRevision { get; private set; }
    public int AssessmentRevision { get; private set; }
    public int ReviewerRevision { get; private set; }
    public int FinalVersion { get; private set; }
    public int ReleasedVersion { get; private set; }
    public Guid? RestrictedCaseId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Reassign(Guid reviewerId, string reviewerName)
    {
        if (Status is not (EmployeeEvaluationStatus.Assigned or EmployeeEvaluationStatus.SupervisorReview))
            throw new InvalidOperationException("The evaluation cannot be reassigned.");
        if (reviewerId == ReviewerEmployeeId || reviewerId == EmployeeId)
            throw new ArgumentException("Select a different eligible reviewer.");
        ReviewerEmployeeId = reviewerId;
        ReviewerName = reviewerName;
        ReviewerRevision++;
    }

    public void Cancel()
    {
        if (ReleasedVersion != 0 || Status is not (EmployeeEvaluationStatus.Assigned or EmployeeEvaluationStatus.SupervisorReview or EmployeeEvaluationStatus.FinalReview))
            throw new InvalidOperationException("The evaluation cannot be cancelled.");
        Status = EmployeeEvaluationStatus.Cancelled;
    }

    public void ChangeGoals(bool reviewerProgress = false)
    {
        if (Status != EmployeeEvaluationStatus.Assigned && !(reviewerProgress && Status == EmployeeEvaluationStatus.SupervisorReview))
            throw new InvalidOperationException("This evaluation does not accept goal changes.");
        GoalRevision++;
    }

    public void ChangeSelfAssessment()
    {
        if (Status != EmployeeEvaluationStatus.Assigned)
            throw new InvalidOperationException("The evaluation is no longer open for self-assessment.");
        AssessmentRevision++;
    }

    public void CompleteSelfAssessment()
    {
        ChangeSelfAssessment();
        Status = EmployeeEvaluationStatus.SupervisorReview;
    }

    public void ReturnSelfAssessment()
    {
        if (Status != EmployeeEvaluationStatus.SupervisorReview)
            throw new InvalidOperationException("The self-assessment can no longer be returned.");
        Status = EmployeeEvaluationStatus.Assigned;
        AssessmentRevision++;
    }

    public void ChangeSupervisorReview(bool selfAssessmentRequired)
    {
        if (Status != EmployeeEvaluationStatus.SupervisorReview && !(Status == EmployeeEvaluationStatus.Assigned && !selfAssessmentRequired))
            throw new InvalidOperationException("The evaluation is not open for supervisor review.");
        AssessmentRevision++;
    }

    public void SubmitSupervisorReview(bool selfAssessmentRequired)
    {
        ChangeSupervisorReview(selfAssessmentRequired);
        Status = EmployeeEvaluationStatus.FinalReview;
    }

    public void ReturnSupervisorReview()
    {
        if (Status != EmployeeEvaluationStatus.FinalReview)
            throw new InvalidOperationException("The supervisor review cannot be returned in this state.");
        Status = EmployeeEvaluationStatus.SupervisorReview;
        AssessmentRevision++;
    }

    public void StartFinalVersion(bool approvalRequired, bool amendment)
    {
        if (amendment ? Status is not (EmployeeEvaluationStatus.Finalized or EmployeeEvaluationStatus.Released or
            EmployeeEvaluationStatus.Acknowledged or EmployeeEvaluationStatus.Completed) : Status != EmployeeEvaluationStatus.FinalReview)
            throw new InvalidOperationException("The evaluation cannot start this final review version.");
        FinalVersion++;
        Status = approvalRequired ? EmployeeEvaluationStatus.UnderApproval : EmployeeEvaluationStatus.Finalized;
    }

    public void FinishFinalApproval(int version, bool approved)
    {
        if (FinalVersion != version || Status != EmployeeEvaluationStatus.UnderApproval)
            throw new InvalidOperationException("The approval is no longer the active final version.");
        Status = approved ? EmployeeEvaluationStatus.Finalized : EmployeeEvaluationStatus.FinalReview;
    }

    public void Release(int version)
    {
        if (Status != EmployeeEvaluationStatus.Finalized || FinalVersion != version)
            throw new InvalidOperationException("Only the current finalized version can be released.");
        ReleasedVersion = version;
        Status = EmployeeEvaluationStatus.Released;
    }

    public void Acknowledge(int version)
    {
        if (ReleasedVersion != version)
            throw new InvalidOperationException("Only the latest released result can be acknowledged.");
        if (Status == EmployeeEvaluationStatus.Released) Status = EmployeeEvaluationStatus.Acknowledged;
        AssessmentRevision++;
    }

    public void Complete(int version)
    {
        if (Status != EmployeeEvaluationStatus.Acknowledged || FinalVersion != version)
            throw new InvalidOperationException("The current released version must be acknowledged before completion.");
        Status = EmployeeEvaluationStatus.Completed;
    }

    public void LinkRestrictedCase(Guid? id)
    {
        if (Status is not (EmployeeEvaluationStatus.Assigned or EmployeeEvaluationStatus.SupervisorReview or EmployeeEvaluationStatus.FinalReview))
            throw new InvalidOperationException("Restricted source references are locked once the final result enters approval or release.");
        RestrictedCaseId = id;
    }

    public void RecordSeparationDisposition()
    {
        if (Status is EmployeeEvaluationStatus.Completed or EmployeeEvaluationStatus.Cancelled)
            throw new InvalidOperationException("The evaluation is already closed.");
        AssessmentRevision++;
    }
}
