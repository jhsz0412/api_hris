using Microsoft.EntityFrameworkCore;
using Performance.Application;
using Performance.Domain;

namespace Performance.Infrastructure;

internal sealed class SelfAssessmentRepository(PerformanceDbContext db) : ISelfAssessments
{
    public Task<SelfAssessment?> FindAsync(Guid company, Guid evaluation, CancellationToken ct) =>
        db.SelfAssessments.SingleOrDefaultAsync(x => x.CompanyId == company && x.EvaluationId == evaluation, ct);

    public Task<SelfAssessmentSubmission[]> SubmissionsAsync(Guid company, Guid assessment, CancellationToken ct) =>
        db.SelfAssessmentSubmissions.AsNoTracking().Where(x => x.CompanyId == company && x.AssessmentId == assessment)
            .OrderByDescending(x => x.Number).ToArrayAsync(ct);

    public void Add(SelfAssessment assessment) => db.SelfAssessments.Add(assessment);
    public void Add(SelfAssessmentSubmission submission) => db.SelfAssessmentSubmissions.Add(submission);
}
