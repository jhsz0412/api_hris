using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class JobOfferRepository(RecruitmentDbContext db, RecruitmentWriteTransaction transaction)
    : IJobOfferRepository
{
    public async Task<JobOfferRow[]> ListAsync(Guid company, Guid? vacancyId, int offset, CancellationToken ct)
    {
        return await (from offer in db.JobOffers.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { offer.CompanyId, Id = offer.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { offer.CompanyId, Id = offer.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in db.ManpowerRequests.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where offer.CompanyId == company && (!vacancyId.HasValue || offer.VacancyId == vacancyId)
            orderby offer.CreatedAtUtc descending, offer.Id
            select new JobOfferRow(offer, application, candidate, vacancy, demand))
            .Skip(offset).Take(100).ToArrayAsync(ct);
    }

    public async Task<JobOfferRow?> LoadAsync(Guid company, Guid offerId, bool track, CancellationToken ct)
    {
        var offers = track ? db.JobOffers : db.JobOffers.AsNoTracking();
        var applications = track ? db.JobApplications : db.JobApplications.AsNoTracking();
        var candidates = track ? db.Candidates : db.Candidates.AsNoTracking();
        var vacancies = track ? db.Vacancies : db.Vacancies.AsNoTracking();
        var demands = track ? db.ManpowerRequests : db.ManpowerRequests.AsNoTracking();
        return await (from offer in offers
            join application in applications on new { offer.CompanyId, Id = offer.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in candidates on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in vacancies on new { offer.CompanyId, Id = offer.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in demands on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where offer.CompanyId == company && offer.Id == offerId
            select new JobOfferRow(offer, application, candidate, vacancy, demand)).SingleOrDefaultAsync(ct);
    }

    public async Task<JobOfferRow?> LatestForApplicationAsync(Guid company, Guid applicationId, bool track, CancellationToken ct)
    {
        var offers = track ? db.JobOffers : db.JobOffers.AsNoTracking();
        var applications = track ? db.JobApplications : db.JobApplications.AsNoTracking();
        var candidates = track ? db.Candidates : db.Candidates.AsNoTracking();
        var vacancies = track ? db.Vacancies : db.Vacancies.AsNoTracking();
        var demands = track ? db.ManpowerRequests : db.ManpowerRequests.AsNoTracking();
        return await (from offer in offers
            join application in applications on new { offer.CompanyId, Id = offer.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in candidates on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in vacancies on new { offer.CompanyId, Id = offer.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in demands on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where offer.CompanyId == company && offer.ApplicationId == applicationId
            orderby offer.Version descending
            select new JobOfferRow(offer, application, candidate, vacancy, demand)).FirstOrDefaultAsync(ct);
    }

    public Task<JobOfferHistory[]> HistoryAsync(Guid company, Guid offerId, CancellationToken ct) =>
        db.JobOfferHistories.AsNoTracking().Where(item => item.CompanyId == company && item.OfferId == offerId)
            .OrderBy(item => item.OccurredAtUtc).ThenBy(item => item.Id).ToArrayAsync(ct);

    public Task<bool> HasReceiptAsync(Guid company, Guid eventId, CancellationToken ct) =>
        db.JobOfferReceipts.AnyAsync(item => item.CompanyId == company && item.EventId == eventId, ct);

    public async Task<JobOfferAccessRow?> AccessAsync(Guid company, string tokenHash, DateTime now, bool track, CancellationToken ct)
    {
        var grants = track ? db.CareerAccessGrants : db.CareerAccessGrants.AsNoTracking();
        var grant = await grants.SingleOrDefaultAsync(item => item.CompanyId == company &&
            item.TokenHash == tokenHash && item.RevokedAtUtc == null && item.ExpiresAtUtc > now &&
            item.ApplicationId.HasValue, ct);
        if (grant?.ApplicationId is not Guid applicationId) return null;
        var offers = track ? db.JobOffers : db.JobOffers.AsNoTracking();
        var offer = await offers.Where(item => item.CompanyId == company && item.ApplicationId == applicationId &&
            (item.Status == JobOfferStatus.Issued || item.Status == JobOfferStatus.Accepted ||
             item.Status == JobOfferStatus.Declined || item.Status == JobOfferStatus.Expired ||
             item.Status == JobOfferStatus.Withdrawn))
            .OrderByDescending(item => item.Version).FirstOrDefaultAsync(ct);
        return offer is null ? null : new(offer, grant);
    }

    public Task<CareerAccessGrant?> AccessGrantForApplicationAsync(Guid company, Guid applicationId, bool track,
        CancellationToken ct) =>
        (track ? db.CareerAccessGrants : db.CareerAccessGrants.AsNoTracking())
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.ApplicationId == applicationId, ct);

    public Task<JobOffer[]> DueApprovalsAsync(DateTime now, int limit, CancellationToken ct) =>
        db.JobOffers.AsNoTracking().Where(item => item.Status == JobOfferStatus.PendingApproval &&
                item.NextAttemptUtc <= now)
            .OrderBy(item => item.NextAttemptUtc).ThenBy(item => item.Id).Take(limit).ToArrayAsync(ct);

    public Task<JobOffer[]> DueExpiryAsync(DateOnly throughDate, int limit, CancellationToken ct) =>
        db.JobOffers.AsNoTracking().Where(item => item.Status == JobOfferStatus.Issued &&
                item.ValidThrough <= throughDate)
            .OrderBy(item => item.ValidThrough).ThenBy(item => item.Id).Take(limit).ToArrayAsync(ct);

    public async Task<JobOfferRow[]> EmployeeOffersAsync(Guid company, Guid employee, CancellationToken ct)
    {
        return await (from offer in db.JobOffers.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { offer.CompanyId, Id = offer.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { offer.CompanyId, Id = offer.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in db.ManpowerRequests.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where offer.CompanyId == company && candidate.EmployeeId == employee &&
                (offer.Status == JobOfferStatus.Issued || offer.Status == JobOfferStatus.Accepted ||
                 offer.Status == JobOfferStatus.Declined || offer.Status == JobOfferStatus.Expired ||
                 offer.Status == JobOfferStatus.Withdrawn)
            orderby offer.CreatedAtUtc descending, offer.Id
            select new JobOfferRow(offer, application, candidate, vacancy, demand))
            .Take(100).ToArrayAsync(ct);
    }

    public async Task<JobOfferEligibleApplicant[]> EligibleApplicantsAsync(Guid company, Guid? assignedEmployee,
        CancellationToken ct)
    {
        var rows = await (from selection in db.CandidateSelections.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { selection.CompanyId, Id = selection.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in db.ManpowerRequests.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where selection.CompanyId == company && selection.Status == CandidateSelectionStatus.Approved &&
                selection.Role == CandidateSelectionRole.Primary && application.IsActive &&
                candidate.Disposition == CandidateDisposition.Active && candidate.RecruitmentConsent &&
                (!assignedEmployee.HasValue || application.RecruiterEmployeeId == assignedEmployee ||
                    vacancy.HiringManagerId == assignedEmployee)
            orderby selection.CreatedAtUtc descending, selection.Id
            select new { Selection = selection, Application = application, Candidate = candidate, Vacancy = vacancy, Demand = demand })
            .Take(200).ToArrayAsync(ct);
        return rows.Where(row => row.Application.CurrentStage().Code is "SELECTED" or "JOB_OFFER")
            .Select(row => new JobOfferEligibleApplicant(row.Selection,
                new(row.Application, row.Candidate, row.Vacancy, row.Demand))).ToArray();
    }

    public Task<CandidateFile[]> HiredCandidateFilesAsync(Guid company, Guid employeeId, Guid? fileId, CancellationToken ct) =>
        (from offer in db.JobOffers.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { offer.CompanyId, Id = offer.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join source in db.Candidates.AsNoTracking() on candidate.CompanyId equals source.CompanyId
            join file in db.CandidateFiles.AsNoTracking() on new { source.CompanyId, CandidateId = source.Id }
                equals new { file.CompanyId, file.CandidateId }
            where offer.CompanyId == company && offer.Status == JobOfferStatus.Accepted &&
                application.Outcome == ApplicationOutcome.Hired && candidate.EmployeeId.HasValue &&
                candidate.EmployeeId == employeeId &&
                (source.Id == candidate.Id || source.MergedIntoId == candidate.Id) &&
                (!fileId.HasValue || file.Id == fileId)
            orderby file.UploadedAtUtc descending, file.Id
            select file).ToArrayAsync(ct);

    public Task<RecruitmentReference?> DeclineReasonAsync(Guid company, Guid reasonId, CancellationToken ct) =>
        db.References.SingleOrDefaultAsync(item => item.CompanyId == company && item.Kind == ReferenceKind.OfferDeclineReason &&
            item.Id == reasonId && item.IsActive, ct);

    public void Add(JobOffer offer) => db.JobOffers.Add(offer);
    public void Add(JobOfferHistory history) => db.JobOfferHistories.Add(history);
    public void Add(JobOfferOutcomeReceipt receipt) => db.JobOfferReceipts.Add(receipt);
    public void Add(ApplicationActivity activity) => db.ApplicationActivities.Add(activity);
    public void Add(CandidateEvent entry) => db.CandidateEvents.Add(entry);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);
}
