using Microsoft.EntityFrameworkCore;
using Performance.Application;
using Performance.Domain;

namespace Performance.Infrastructure;

internal sealed class SupervisorReviewRepository(PerformanceDbContext db) : ISupervisorReviews
{
    public Task<SupervisorReview?> FindAsync(Guid company, Guid evaluation, int reviewerRevision, CancellationToken ct) =>
        db.SupervisorReviews.SingleOrDefaultAsync(x => x.CompanyId == company && x.EvaluationId == evaluation &&
            x.ReviewerRevision == reviewerRevision, ct);

    public Task<SupervisorReviewSubmission[]> SubmissionsAsync(Guid company, Guid review, CancellationToken ct) =>
        db.SupervisorReviewSubmissions.AsNoTracking().Where(x => x.CompanyId == company && x.ReviewId == review)
            .OrderByDescending(x => x.Number).ToArrayAsync(ct);

    public void Add(SupervisorReview review) => db.SupervisorReviews.Add(review);
    public void Add(SupervisorReviewSubmission submission) => db.SupervisorReviewSubmissions.Add(submission);
}
