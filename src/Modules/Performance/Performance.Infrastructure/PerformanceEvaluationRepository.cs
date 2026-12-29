using Microsoft.EntityFrameworkCore;
using Performance.Application;
using Performance.Domain;

namespace Performance.Infrastructure;

internal sealed class PerformanceEvaluationRepository(PerformanceDbContext db) : IPerformanceEvaluations
{
    public Task<PerformancePeriodView[]> PeriodsAsync(Guid company, CancellationToken ct) =>
        db.Periods.AsNoTracking().Where(x => x.CompanyId == company).OrderByDescending(x => x.CoverageStart).ThenBy(x => x.Name)
            .Select(x => new PerformancePeriodView(x.Id, x.Name, x.CoverageStart, x.CoverageEnd, x.Deadlines, x.TemplateRevisionId,
                x.EvaluationTypeId, x.DepartmentId, x.PositionId, x.EmploymentTypeId, x.Status,
                db.Evaluations.Count(e => e.CompanyId == company && e.PeriodId == x.Id && e.Status != EmployeeEvaluationStatus.Cancelled),
                db.Evaluations.Count(e => e.CompanyId == company && e.PeriodId == x.Id && e.Status == EmployeeEvaluationStatus.Cancelled),
                x.RowVersion)).ToArrayAsync(ct);

    public Task<EvaluationPeriod?> PeriodAsync(Guid company, Guid id, CancellationToken ct) =>
        db.Periods.SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public async Task<PerformancePeriodTemplate[]> PublishedTemplatesAsync(Guid company, CancellationToken ct)
    {
        var found = await (from revision in CurrentRevisions(company)
                           join template in db.Templates.AsNoTracking() on new { revision.CompanyId, Id = revision.TemplateId }
                               equals new { template.CompanyId, template.Id }
                           orderby template.Code
                           select new { template.Code, Revision = revision }).ToArrayAsync(ct);
        return found.Select(x =>
        {
            var definition = x.Revision.Definition();
            return new PerformancePeriodTemplate(x.Revision.Id, definition.Name, x.Code, x.Revision.Number,
                x.Revision.EvaluationTypeName, definition.DepartmentId, definition.PositionId, definition.EmploymentTypeId);
        }).ToArray();
    }

    public Task<EvaluationTemplateRevision?> RevisionAsync(Guid company, Guid id, bool publishedOnly, CancellationToken ct) =>
        publishedOnly
            ? CurrentRevisions(company).SingleOrDefaultAsync(x => x.Id == id, ct)
            : db.Revisions.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<EmployeeEvaluation?> EvaluationAsync(Guid company, Guid id, CancellationToken ct) =>
        db.Evaluations.SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<EmployeeEvaluation[]> PeriodEvaluationsAsync(Guid company, Guid period, CancellationToken ct) =>
        db.Evaluations.Where(x => x.CompanyId == company && x.PeriodId == period).ToArrayAsync(ct);

    public Task<PerformanceEvaluationRow[]> EvaluationRowsAsync(Guid company, Guid? period, Guid? employee, Guid? reviewer, CancellationToken ct) =>
        (from evaluation in db.Evaluations.AsNoTracking()
         join cycle in db.Periods.AsNoTracking() on new { evaluation.CompanyId, Id = evaluation.PeriodId } equals new { cycle.CompanyId, cycle.Id }
         where evaluation.CompanyId == company && (!period.HasValue || evaluation.PeriodId == period) &&
             (!employee.HasValue || evaluation.EmployeeId == employee) && (!reviewer.HasValue || evaluation.ReviewerEmployeeId == reviewer)
         orderby cycle.CoverageStart descending, evaluation.Employment.EmployeeName, evaluation.Id
         select new PerformanceEvaluationRow(evaluation.Id, cycle.Id, cycle.Name, evaluation.Employment,
             evaluation.ReviewerEmployeeId, evaluation.ReviewerName, evaluation.Status, evaluation.RowVersion)).ToArrayAsync(ct);

    public Task<PerformanceHistoryView[]> HistoryAsync(Guid company, Guid period, Guid? evaluation, CancellationToken ct) =>
        db.LifecycleEvents.AsNoTracking().Where(x => x.CompanyId == company && x.PeriodId == period && x.EvaluationId == evaluation &&
            x.Action != "Restricted case reference changed")
            .OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id)
            .Select(x => new PerformanceHistoryView(x.Action, x.ActorUserId, x.OccurredAtUtc, x.Reason, x.PreviousReviewerId, x.NewReviewerId))
            .ToArrayAsync(ct);

    public void Add(EvaluationPeriod value) => db.Periods.Add(value);
    public void Add(EmployeeEvaluation value) => db.Evaluations.Add(value);
    public void Add(PerformanceLifecycleEvent value) => db.LifecycleEvents.Add(value);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    private IQueryable<EvaluationTemplateRevision> CurrentRevisions(Guid company) =>
        from revision in db.Revisions.AsNoTracking()
        join template in db.Templates.AsNoTracking() on new { revision.CompanyId, Id = revision.TemplateId } equals new { template.CompanyId, template.Id }
        where template.CompanyId == company && template.Status == EvaluationTemplateStatus.Published && revision.Number == template.PublishedRevision
        select revision;
}
