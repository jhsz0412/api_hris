using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class CompletedHireReader(RecruitmentDbContext db) : ICompletedHireReader
{
    public Task<CompletedHire[]> ListAsync(Guid companyId, CancellationToken ct) =>
        (from offer in db.JobOffers.AsNoTracking()
         join application in db.JobApplications.AsNoTracking()
             on new { offer.CompanyId, Id = offer.ApplicationId } equals new { application.CompanyId, application.Id }
         join candidate in db.Candidates.AsNoTracking()
             on new { application.CompanyId, Id = application.CandidateId } equals new { candidate.CompanyId, candidate.Id }
         where offer.CompanyId == companyId && application.Outcome == ApplicationOutcome.Hired && candidate.EmployeeId.HasValue &&
             offer.Status == JobOfferStatus.Accepted && db.JobOfferHistories.Any(history =>
                 history.CompanyId == companyId && history.OfferId == offer.Id && history.Action == "Hiring completed")
         orderby application.OutcomeAtUtc descending, offer.Id
         select new CompletedHire(offer.Id, candidate.EmployeeId!.Value, offer.Number)).ToArrayAsync(ct);
}
