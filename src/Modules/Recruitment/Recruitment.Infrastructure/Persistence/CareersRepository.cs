using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class CareersRepository(RecruitmentDbContext db, RecruitmentWriteTransaction transaction) : ICareersRepository
{
    private sealed class PublishedRow
    {
        public required JobPosting Posting { get; init; }
        public required Vacancy Vacancy { get; init; }
        public required ManpowerRequest Requisition { get; init; }
    }

    private IQueryable<PublishedRow> Published(Guid company, PostingAudience audience, DateOnly today) =>
        from posting in db.JobPostings.AsNoTracking()
        join vacancy in db.Vacancies.AsNoTracking() on new { posting.CompanyId, Id = posting.VacancyId } equals new { vacancy.CompanyId, vacancy.Id }
        join demand in db.ManpowerRequests.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId } equals new { demand.CompanyId, demand.Id }
        join pipeline in db.Pipelines.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.PipelineId } equals new { pipeline.CompanyId, pipeline.Id }
        where posting.CompanyId == company && posting.Audience == audience && posting.Status == PostingStatus.Published &&
            demand.Status == ManpowerStatus.Approved && pipeline.IsActive && vacancy.Status == VacancyStatus.Open &&
            vacancy.Headcount > vacancy.HiredHeadcount + vacancy.ReservedHeadcount && vacancy.OpensOn <= today && today <= vacancy.ClosesOn
        select new PublishedRow { Posting = posting, Vacancy = vacancy, Requisition = demand };

    public Task<CareerListingRow[]> PublishedAsync(Guid company, PostingAudience audience, DateOnly today, string? search, WorkArrangement? arrangement, int offset, CancellationToken ct)
    {
        var query = Published(company, audience, today);
        if (search is { Length: > 0 }) query = query.Where(x => x.Vacancy.Title.Contains(search) || x.Vacancy.Description.Contains(search));
        if (arrangement.HasValue) query = query.Where(x => x.Vacancy.Arrangement == arrangement);
        // Show a single result for a vacancy even when more than one channel is published to this audience.
        var visible = query.Where(x => x.Posting.Number == db.JobPostings
            .Where(other => other.CompanyId == company && other.VacancyId == x.Vacancy.Id && other.Audience == audience && other.Status == PostingStatus.Published)
            .Min(other => other.Number));
        return visible.OrderBy(x => x.Vacancy.ClosesOn).ThenBy(x => x.Posting.Id).Skip(offset).Take(25)
            .Select(x => new CareerListingRow(x.Posting, x.Vacancy, x.Requisition)).ToArrayAsync(ct);
    }

    public Task<CareerListingRow?> PublishedAsync(Guid company, Guid posting, PostingAudience audience, DateOnly today, CancellationToken ct) =>
        Published(company, audience, today).Where(x => x.Posting.Id == posting)
            .Select(x => new CareerListingRow(x.Posting, x.Vacancy, x.Requisition)).SingleOrDefaultAsync(ct);

    public Task<CareerVerification?> VerificationAsync(Guid company, Guid posting, string hash, bool track, CancellationToken ct) =>
        (track ? db.CareerVerifications : db.CareerVerifications.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == company && x.PostingId == posting && x.TokenHash == hash, ct);

    public Task<bool> RecentVerificationAsync(Guid company, string normalizedEmail, DateTime after, CancellationToken ct) =>
        db.CareerVerifications.AnyAsync(x => x.CompanyId == company && x.NormalizedEmail == normalizedEmail && x.IssuedAtUtc >= after, ct);

    public Task<CareerAccessGrant?> AccessAsync(Guid company, string hash, bool track, CancellationToken ct) =>
        (track ? db.CareerAccessGrants : db.CareerAccessGrants.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == company && x.TokenHash == hash, ct);

    public Task<CareerAccessGrant?> ReceiptAsync(Guid company, Guid key, CancellationToken ct) =>
        db.CareerAccessGrants.SingleOrDefaultAsync(x => x.CompanyId == company && x.SubmissionKey == key, ct);

    public Task<JobApplication?> ApplicationAsync(Guid company, Guid id, CancellationToken ct) =>
        db.JobApplications.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<EmployeeApplicationDocumentLink[]> EmployeeDocumentsAsync(Guid company, Guid applicationId,
        CancellationToken ct) =>
        db.EmployeeApplicationDocuments.AsNoTracking()
            .Where(x => x.CompanyId == company && x.ApplicationId == applicationId)
            .OrderBy(x => x.DocumentId)
            .Select(x => new EmployeeApplicationDocumentLink(x.EmployeeId, x.DocumentId, x.VersionId))
            .ToArrayAsync(ct);

    public Task<Candidate?> InternalCandidateAsync(Guid company, Guid employee, CancellationToken ct) =>
        db.Candidates.SingleOrDefaultAsync(x => x.CompanyId == company && x.EmployeeId == employee, ct);

    public Task<bool> ActiveEmailApplicationAsync(Guid company, Guid vacancy, string normalizedEmail, CancellationToken ct) =>
        (from application in db.JobApplications
         join original in db.Candidates on new { application.CompanyId, Id = application.OriginalCandidateId } equals new { original.CompanyId, original.Id }
         join current in db.Candidates on new { application.CompanyId, Id = application.CandidateId } equals new { current.CompanyId, current.Id }
         where application.CompanyId == company && application.VacancyId == vacancy && application.IsActive &&
             (original.NormalizedEmail == normalizedEmail || current.NormalizedEmail == normalizedEmail)
         select application.Id).AnyAsync(ct);

    public Task<bool> HasEmailApplicationAsync(Guid company, Guid vacancy, string normalizedEmail, CancellationToken ct) =>
        (from application in db.JobApplications
         join original in db.Candidates on new { application.CompanyId, Id = application.OriginalCandidateId } equals new { original.CompanyId, original.Id }
         join current in db.Candidates on new { application.CompanyId, Id = application.CandidateId } equals new { current.CompanyId, current.Id }
         where application.CompanyId == company && application.VacancyId == vacancy &&
             (original.NormalizedEmail == normalizedEmail || current.NormalizedEmail == normalizedEmail)
         select application.Id).AnyAsync(ct);

    public async Task<(JobApplication Application, string VacancyTitle)[]> EmployeeApplicationsAsync(Guid company, Guid employee, CancellationToken ct)
    {
        var list = await (from application in db.JobApplications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.OriginalCandidateId } equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId } equals new { vacancy.CompanyId, vacancy.Id }
            where application.CompanyId == company && candidate.EmployeeId == employee
            orderby application.SubmittedAtUtc descending, application.Id
            select new { Application = application, vacancy.Title }).ToArrayAsync(ct);
        return list.Select(x => (x.Application, x.Title)).ToArray();
    }

    public void Add(CareerVerification verification) => db.CareerVerifications.Add(verification);
    public void Add(CareerAccessGrant access) => db.CareerAccessGrants.Add(access);
    public void Add(EmployeeApplicationDocument document) => db.EmployeeApplicationDocuments.Add(document);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);
}
