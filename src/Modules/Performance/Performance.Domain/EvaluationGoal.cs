namespace Performance.Domain;

public enum PerformanceGoalStatus { Draft = 1, Agreed, InProgress, Achieved, NotAchieved, Cancelled }
public enum GoalMeasurementType { Numeric = 1, Percentage, Milestone, Qualitative }
public enum GoalDirection { HigherIsBetter = 1, LowerIsBetter }
public enum GoalParticipant { Employee = 1, Reviewer, HumanResources }

public sealed record GoalTarget(string Title, string? Description, GoalMeasurementType MeasurementType, string? Unit,
    decimal? Baseline, decimal? Target, GoalDirection? Direction, DateOnly TargetDate, string ExpectedOutcome)
{
    internal void Validate(EvaluationPeriod period)
    {
        if (!EvaluationValidation.Required(Title, 150) || !EvaluationValidation.Required(ExpectedOutcome, 2000) ||
            Description?.Length > 2000 || Unit?.Length > 60 || TargetDate < period.CoverageStart || TargetDate > period.CoverageEnd ||
            !Enum.IsDefined(MeasurementType))
            throw new ArgumentException("Provide a goal title, expected outcome, and target date within the evaluation period.");
        if (MeasurementType == GoalMeasurementType.Qualitative)
        {
            if (Baseline.HasValue || Target.HasValue || Direction.HasValue || !string.IsNullOrWhiteSpace(Unit))
                throw new ArgumentException("Qualitative goals use an expected outcome without a numeric unit, target, or baseline.");
            return;
        }
        if (MeasurementType == GoalMeasurementType.Numeric && !EvaluationValidation.Required(Unit, 60))
            throw new ArgumentException("Provide a measurement unit for a numeric goal.");
        if (MeasurementType is GoalMeasurementType.Percentage or GoalMeasurementType.Milestone && !string.IsNullOrWhiteSpace(Unit))
            throw new ArgumentException("Percentage and milestone measurements use their standard units.");
        if (!Baseline.HasValue || !Target.HasValue || !ValidMeasurement(Baseline.Value) || !ValidMeasurement(Target.Value) ||
            Direction is null || !Enum.IsDefined(Direction.Value) ||
            (Direction == GoalDirection.HigherIsBetter ? Target <= Baseline : Target >= Baseline))
            throw new ArgumentException("Provide distinct valid baseline and target values in the expected improvement direction.");
    }

    internal bool ValidMeasurement(decimal value) => MeasurementType switch
    {
        GoalMeasurementType.Percentage => value is >= 0 and <= 100 && decimal.Round(value, 4) == value,
        GoalMeasurementType.Milestone => value is 0 or 1,
        GoalMeasurementType.Numeric => value is >= -999999999999m and <= 999999999999m && decimal.Round(value, 4) == value,
        _ => false
    };
}

public sealed class EvaluationGoal
{
    private EvaluationGoal() { }
    public EvaluationGoal(EmployeeEvaluation evaluation, EvaluationPeriod period, int category, int criterion,
        decimal weight, GoalTarget target, GoalParticipant proposer)
    {
        CompanyId = evaluation.CompanyId;
        PeriodId = evaluation.PeriodId;
        EvaluationId = evaluation.Id;
        Category = category;
        Criterion = criterion;
        Weight = weight;
        Propose(period, target, proposer);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid EvaluationId { get; private set; }
    public int Category { get; private set; }
    public int Criterion { get; private set; }
    public decimal Weight { get; private set; }
    public GoalTarget Target { get; private set; } = null!;
    public PerformanceGoalStatus Status { get; private set; } = PerformanceGoalStatus.Draft;
    public GoalParticipant ProposedBy { get; private set; }
    public decimal? Actual { get; private set; }
    public bool? QualitativeAchievement { get; private set; }
    public string? Remarks { get; private set; }
    public string? VerificationRemarks { get; private set; }
    public Guid? DocumentId { get; private set; }
    public Guid? DocumentVersionId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Propose(EvaluationPeriod period, GoalTarget target, GoalParticipant proposer)
    {
        if (Status != PerformanceGoalStatus.Draft)
            throw new InvalidOperationException("Use an authorized amendment to change an agreed target.");
        target.Validate(period);
        Target = target;
        ProposedBy = proposer;
    }

    public void Agree(GoalParticipant participant)
    {
        if (Status != PerformanceGoalStatus.Draft)
            throw new InvalidOperationException("Only a draft goal can be agreed.");
        if (participant == ProposedBy && participant != GoalParticipant.HumanResources)
            throw new InvalidOperationException("The other participant must agree to the proposed target.");
        Status = PerformanceGoalStatus.Agreed;
    }

    public void Amend(EvaluationPeriod period, GoalTarget target)
    {
        if (Status is not (PerformanceGoalStatus.Agreed or PerformanceGoalStatus.InProgress))
            throw new InvalidOperationException("Only an agreed or in-progress goal can be amended.");
        if (Target.MeasurementType != target.MeasurementType && (Actual.HasValue || QualitativeAchievement.HasValue))
            throw new ArgumentException("The measurement type cannot change once achievement has been recorded.");
        target.Validate(period);
        Target = target;
    }

    public void UpdateProgress(decimal? actual, string? remarks, Guid? document, Guid? version)
    {
        if (Status is not (PerformanceGoalStatus.Agreed or PerformanceGoalStatus.InProgress))
            throw new InvalidOperationException("Only agreed or in-progress goals accept progress updates.");
        if (remarks?.Length > 2000 || actual.HasValue && !Target.ValidMeasurement(actual.Value) || document.HasValue != version.HasValue)
            throw new ArgumentException("Check the actual measurement, remarks, and evidence.");
        Actual = actual;
        Remarks = remarks?.Trim();
        DocumentId = document;
        DocumentVersionId = version;
        Status = PerformanceGoalStatus.InProgress;
    }

    public void Resolve(bool? qualitativeAchievement, string? remarks)
    {
        if (Status is not (PerformanceGoalStatus.Agreed or PerformanceGoalStatus.InProgress))
            throw new InvalidOperationException("Only agreed or in-progress goals can be resolved.");
        if (!EvaluationValidation.Required(remarks, 2000))
            throw new ArgumentException("Provide verification remarks.");
        bool achieved;
        if (Target.MeasurementType == GoalMeasurementType.Qualitative)
            achieved = qualitativeAchievement ?? throw new ArgumentException("Record whether the qualitative outcome was achieved.");
        else
        {
            if (!Actual.HasValue || qualitativeAchievement.HasValue)
                throw new ArgumentException("Resolve this goal using its recorded actual measurement.");
            achieved = Target.Direction == GoalDirection.HigherIsBetter ? Actual >= Target.Target : Actual <= Target.Target;
        }
        QualitativeAchievement = qualitativeAchievement;
        VerificationRemarks = remarks!.Trim();
        Status = achieved ? PerformanceGoalStatus.Achieved : PerformanceGoalStatus.NotAchieved;
    }

    public void Cancel()
    {
        if (Status == PerformanceGoalStatus.Cancelled)
            throw new InvalidOperationException("The goal is already cancelled.");
        Status = PerformanceGoalStatus.Cancelled;
    }

    public decimal? Attainment()
    {
        if (Target.MeasurementType == GoalMeasurementType.Qualitative)
            return QualitativeAchievement.HasValue ? QualitativeAchievement.Value ? 100m : 0m : null;
        if (Actual is not decimal actual || Target.Baseline is not decimal baseline || Target.Target is not decimal target || target == baseline)
            return null;
        return decimal.Round(Math.Clamp((actual - baseline) / (target - baseline) * 100m, 0m, 100m),
            2, MidpointRounding.AwayFromZero);
    }
}
