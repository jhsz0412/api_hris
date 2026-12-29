using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Performance.Application;
using Performance.Domain;

namespace Performance.Infrastructure;

internal sealed class PerformanceHistoryRepository(PerformanceDbContext db) : IPerformanceHistory
{
    public async Task<PerformanceOverviewAssignment[]> AssignmentsAsync(Guid company, Guid? period, Guid? department, CancellationToken ct)
    {
        var rows = await db.Evaluations.AsNoTracking().Where(x => x.CompanyId == company &&
            (!period.HasValue || x.PeriodId == period) && (!department.HasValue || x.Employment.DepartmentId == department))
            .Select(x => new { x.PeriodId, x.Employment.DepartmentId, x.Employment.DepartmentName, x.Status, x.TemplateRevisionId }).ToArrayAsync(ct);
        var revisionIds = rows.Select(x => x.TemplateRevisionId).Distinct().ToArray();
        var requirements = await db.Revisions.AsNoTracking().Where(x => x.CompanyId == company && revisionIds.Contains(x.Id))
            .Select(x => new { x.Id, x.DefinitionJson }).ToDictionaryAsync(x => x.Id,
                x => JsonSerializer.Deserialize<EvaluationTemplateDefinition>(x.DefinitionJson)!.RequiresSelfAssessment, ct);
        return rows.Select(x => new PerformanceOverviewAssignment(x.PeriodId, x.DepartmentId, x.DepartmentName, x.Status,
            requirements[x.TemplateRevisionId])).ToArray();
    }

    public Task<PerformanceOverviewRating[]> RatingsAsync(Guid company, Guid? period, Guid? department, CancellationToken ct) =>
        (from evaluation in db.Evaluations.AsNoTracking()
         join result in db.FinalResults.AsNoTracking() on new { evaluation.CompanyId, Id = evaluation.Id, Version = evaluation.ReleasedVersion }
             equals new { result.CompanyId, Id = result.EvaluationId, result.Version }
         join revision in db.Revisions.AsNoTracking() on new { evaluation.CompanyId, Id = evaluation.TemplateRevisionId } equals new { revision.CompanyId, revision.Id }
         join cycle in db.Periods.AsNoTracking() on new { evaluation.CompanyId, Id = evaluation.PeriodId } equals new { cycle.CompanyId, cycle.Id }
         where evaluation.CompanyId == company && result.ReleasedAtUtc.HasValue && (!period.HasValue || evaluation.PeriodId == period) &&
             (!department.HasValue || evaluation.Employment.DepartmentId == department)
         select new PerformanceOverviewRating(evaluation.EmployeeId, cycle.Id, cycle.Name, evaluation.Employment.DepartmentId, evaluation.Employment.DepartmentName,
             revision.RatingScaleName, revision.RatingJson, result.Rating, result.Classification)).ToArrayAsync(ct);

    public async Task<PerformanceResultReference[]> ReleasedAsync(Guid company, Guid employee, CancellationToken ct)
    {
        var items = await (from evaluation in db.Evaluations.AsNoTracking()
                           join result in db.FinalResults.AsNoTracking() on new { evaluation.CompanyId, Id = evaluation.Id }
                               equals new { result.CompanyId, Id = result.EvaluationId }
                           join revision in db.Revisions.AsNoTracking() on new { evaluation.CompanyId, Id = evaluation.TemplateRevisionId } equals new { revision.CompanyId, revision.Id }
                           join cycle in db.Periods.AsNoTracking() on new { evaluation.CompanyId, Id = evaluation.PeriodId } equals new { cycle.CompanyId, cycle.Id }
                           join type in db.Types.AsNoTracking() on new { cycle.CompanyId, Id = cycle.EvaluationTypeId } equals new { type.CompanyId, type.Id }
                           join review in db.SupervisorReviewSubmissions.AsNoTracking() on new { result.CompanyId, Id = result.SupervisorSubmissionId }
                               equals new { review.CompanyId, review.Id }
                           where evaluation.CompanyId == company && evaluation.EmployeeId == employee && result.ReleasedAtUtc.HasValue
                           orderby result.ReleasedAtUtc descending
                           select new { result.Id, result.EvaluationId, result.PeriodId, cycle.Name, revision.EvaluationTypeName,
                               type.Code, result.Version, result.Rating, result.Classification, review.ContentJson, result.ReleasedAtUtc }).ToArrayAsync(ct);
        return items.Select(x =>
        {
            var submitted = JsonSerializer.Deserialize<SupervisorReviewContent>(x.ContentJson)!;
            return new PerformanceResultReference(x.Id, x.EvaluationId, x.PeriodId, x.Name, x.EvaluationTypeName, x.Code == "PROBATIONARY",
                x.Version, x.Rating, x.Classification, submitted.Recommendations, submitted.PersonnelRecommendation,
                DateTime.SpecifyKind(x.ReleasedAtUtc!.Value, DateTimeKind.Utc));
        }).ToArray();
    }
}
