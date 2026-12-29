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
    public byte[] RowVersion { get; private set; } = [];

    public void Reassign(Guid reviewerId, string reviewerName)
    {
        if (Status is not (EmployeeEvaluationStatus.Assigned or EmployeeEvaluationStatus.SupervisorReview))
            throw new InvalidOperationException("The evaluation cannot be reassigned.");
        if (reviewerId == ReviewerEmployeeId || reviewerId == EmployeeId)
            throw new ArgumentException("Select a different eligible reviewer.");
        ReviewerEmployeeId = reviewerId;
        ReviewerName = reviewerName;
    }

    public void Cancel()
    {
        if (Status is not (EmployeeEvaluationStatus.Assigned or EmployeeEvaluationStatus.SupervisorReview))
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
}
