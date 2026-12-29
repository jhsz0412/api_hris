using Performance.Domain;

namespace Performance.Application;

public sealed record PerformanceOverviewAssignment(Guid PeriodId, Guid DepartmentId, string DepartmentName,
    EmployeeEvaluationStatus Status, bool RequiresSelfAssessment);
public sealed record PerformanceOverviewRating(Guid EmployeeId, Guid PeriodId, string PeriodName, Guid DepartmentId, string DepartmentName,
    string ScaleName, string ScaleDefinition, decimal Rating, string Classification);
public sealed record PerformanceOverviewSelection(Guid Id, string Name);
public sealed record PerformanceOverviewData(PerformanceOverviewSelection[] Periods, PerformanceOverviewSelection[] Departments,
    int ActivePeriods, int Assigned, int PendingSelfAssessment, int PendingSupervisor, int PendingFinalReview, int PendingApproval,
    int Completed, decimal CompletionPercent, int ActivePlans, int OverduePlans, PerformanceRatingCohort[] Ratings);
public sealed record PerformanceRatingBucket(string Classification, int Count);
public sealed record PerformanceRatingCohort(Guid PeriodId, string PeriodName, Guid DepartmentId, string DepartmentName,
    string ScaleName, decimal Minimum, decimal Maximum, int Count, decimal Average, PerformanceRatingBucket[] Distribution);
public sealed record PerformanceResultReference(Guid ResultId, Guid EvaluationId, Guid PeriodId, string PeriodName,
    string EvaluationType, bool Probationary, int Version, decimal Rating, string Classification, string? Recommendations,
    PersonnelRecommendationType? PersonnelRecommendation, DateTime ReleasedAtUtc);
public sealed record PerformanceEmployeeHistory(PerformanceResultReference[] Results, PerformancePlanReference[] Plans);
public sealed record PerformancePlanReference(Guid Id, string Title, DateOnly Start, DateOnly Target, ImprovementPlanStatus Status);

public interface IPerformanceHistory
{
    Task<PerformanceOverviewAssignment[]> AssignmentsAsync(Guid company, Guid? period, Guid? department, CancellationToken ct);
    Task<PerformanceOverviewRating[]> RatingsAsync(Guid company, Guid? period, Guid? department, CancellationToken ct);
    Task<PerformanceResultReference[]> ReleasedAsync(Guid company, Guid employee, CancellationToken ct);
}

public sealed class PerformanceHistoryService(IPerformanceHistory history, IPerformanceEvaluations evaluations, IImprovementPlans plans,
    IPerformanceAccess access, IPerformanceDirectory directory)
{
    public async Task<PerformanceOverviewData> OverviewAsync(Guid? periodId, Guid? departmentId, CancellationToken ct)
    {
        var company = access.Require(PerformancePermissions.OverviewRead, false).CompanyId;
        var periods = await evaluations.PeriodsAsync(company, ct);
        if (periodId.HasValue && !periods.Any(x => x.Id == periodId)) throw new KeyNotFoundException();
        var departments = (await directory.ApplicabilityAsync(company, ct)).Departments;
        if (departmentId.HasValue && !departments.Any(x => x.Id == departmentId)) throw new KeyNotFoundException();
        var assignments = await history.AssignmentsAsync(company, periodId, departmentId, ct);
        var activeAssignments = assignments.Where(x => x.Status != EmployeeEvaluationStatus.Cancelled).ToArray();
        var ratings = Cohorts(await history.RatingsAsync(company, periodId, departmentId, ct));
        var today = await directory.TodayAsync(company, ct);
        var activePlans = (await plans.ListAsync(company, null, null, true, ct)).Where(x => x.IsActive).ToArray();
        var completed = activeAssignments.Count(x => x.Status == EmployeeEvaluationStatus.Completed);
        return new(periods.Select(x => new PerformanceOverviewSelection(x.Id, x.Name)).ToArray(),
            departments.Select(x => new PerformanceOverviewSelection(x.Id, x.Name)).ToArray(),
            periods.Count(x => x.Status is EvaluationPeriodStatus.Open or EvaluationPeriodStatus.InReview), activeAssignments.Length,
            activeAssignments.Count(x => x.Status == EmployeeEvaluationStatus.Assigned && x.RequiresSelfAssessment),
            activeAssignments.Count(x => x.Status == EmployeeEvaluationStatus.SupervisorReview ||
                x.Status == EmployeeEvaluationStatus.Assigned && !x.RequiresSelfAssessment),
            activeAssignments.Count(x => x.Status == EmployeeEvaluationStatus.FinalReview),
            activeAssignments.Count(x => x.Status == EmployeeEvaluationStatus.UnderApproval), completed,
            activeAssignments.Length == 0 ? 0m : decimal.Round(100m * completed / activeAssignments.Length, 1),
            activePlans.Length, activePlans.Count(x => x.TargetDate < today), ratings);
    }

    public async Task<PerformanceEmployeeHistory> EmployeeAsync(Guid employee, CancellationToken ct)
    {
        var company = access.Require(PerformancePermissions.HistoryRead, false).CompanyId;
        var rows = await history.ReleasedAsync(company, employee, ct);
        var planRows = await plans.ListAsync(company, employee, null, true, ct);
        return new(rows, planRows.Select(x => new PerformancePlanReference(x.Id, x.Title, x.StartDate, x.TargetDate, x.Status)).ToArray());
    }

    public static PerformanceRatingCohort[] Cohorts(IEnumerable<PerformanceOverviewRating> data)
    {
        const int minimum = 5;
        return data.GroupBy(x => new { x.PeriodId, x.PeriodName, x.DepartmentId, x.DepartmentName, x.ScaleName, x.ScaleDefinition })
            .Where(group => group.Select(x => x.EmployeeId).Distinct().Count() >= minimum).Select(group =>
            {
                var scale = System.Text.Json.JsonSerializer.Deserialize<RatingDefinition>(group.Key.ScaleDefinition)!;
                var buckets = group.GroupBy(x => x.Classification).ToArray();
                var distribution = buckets.All(x => x.Select(y => y.EmployeeId).Distinct().Count() >= minimum)
                    ? buckets.Select(x => new PerformanceRatingBucket(x.Key, x.Count())).OrderBy(x => x.Classification).ToArray()
                    : [];
                return new PerformanceRatingCohort(group.Key.PeriodId, group.Key.PeriodName, group.Key.DepartmentId,
                    group.Key.DepartmentName, group.Key.ScaleName, scale.Levels.Min(x => x.Value), scale.Levels.Max(x => x.Value),
                    group.Count(), decimal.Round(group.Average(x => x.Rating), 2, MidpointRounding.AwayFromZero), distribution);
            }).OrderBy(x => x.PeriodName).ThenBy(x => x.DepartmentName).ThenBy(x => x.ScaleName).ToArray();
    }
}
