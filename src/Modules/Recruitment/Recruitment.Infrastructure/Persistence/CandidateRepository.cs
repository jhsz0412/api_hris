using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class CandidateRepository(RecruitmentDbContext db, RecruitmentWriteTransaction transaction) : ICandidateRepository
{
    public Task<Candidate[]> ListAsync(Guid company, CandidateListQuery query, Guid[] employeeMatches, CancellationToken ct)
    {
        var list = db.Candidates.AsNoTracking().Where(x => x.CompanyId == company &&
            (query.Archived ? x.Disposition != CandidateDisposition.Active : x.Disposition == CandidateDisposition.Active));
        if (query.TalentPool) list = list.Where(x => x.TalentCategoryId.HasValue && x.TalentPoolConsent && x.Disposition == CandidateDisposition.Active);
        if (query.SourceId.HasValue) list = list.Where(x => x.SourceId == query.SourceId);
        if (query.CategoryId.HasValue) list = list.Where(x => x.TalentCategoryId == query.CategoryId);
        if (query.Availability.HasValue) list = list.Where(x => x.Availability == query.Availability);
        if (query.Search is { Length: > 0 } search)
        {
            var normalized = search.ToUpperInvariant();
            list = list.Where(x => employeeMatches.Contains(x.EmployeeId!.Value) || x.Number.Contains(search) ||
                (x.FirstName + " " + x.LastName).Contains(search) || x.NormalizedEmail!.Contains(normalized) ||
                x.NormalizedPhone!.Contains(search) || x.TagsJson.Contains(search));
        }
        return list.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(query.Offset).Take(50).ToArrayAsync(ct);
    }

    public Task<Candidate?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.Candidates : db.Candidates.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<Candidate?> ReplayAsync(Guid company, Guid key, CancellationToken ct) =>
        db.Candidates.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company && x.CreationKey == key, ct);

    public Task<Candidate[]> DuplicatesAsync(Guid company, Candidate candidate, CancellationToken ct) =>
        db.Candidates.AsNoTracking().Where(x => x.CompanyId == company && x.Id != candidate.Id && x.Disposition == CandidateDisposition.Active &&
            (candidate.NormalizedEmail != null && x.NormalizedEmail == candidate.NormalizedEmail ||
             candidate.NormalizedPhone != null && x.NormalizedPhone == candidate.NormalizedPhone ||
             candidate.EmployeeId != null && x.EmployeeId == candidate.EmployeeId)).OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Take(50).ToArrayAsync(ct);

    public Task<Candidate[]> AliasesAsync(Guid company, Guid canonical, CancellationToken ct) =>
        db.Candidates.Where(x => x.CompanyId == company && x.MergedIntoId == canonical).ToArrayAsync(ct);

    public Task<Guid[]> RetentionCompaniesAsync(CancellationToken ct) =>
        db.Candidates.AsNoTracking().Where(x => x.RetainUntil.HasValue && !x.LegalHold && !x.DataDisposed)
            .Select(x => x.CompanyId).Distinct().ToArrayAsync(ct);

    public Task<Candidate[]> DueRetentionCandidatesAsync(Guid company, DateOnly businessDate, int take, CancellationToken ct) =>
        db.Candidates.AsNoTracking().Where(x => x.CompanyId == company && x.RetainUntil <= businessDate &&
                !x.LegalHold && !x.DataDisposed)
            .OrderBy(x => x.RetainUntil).ThenBy(x => x.Id).Take(take).ToArrayAsync(ct);

    public Task<bool> HasActiveApplicationsAsync(Guid company, Guid[] candidateIds, CancellationToken ct) =>
        db.JobApplications.AnyAsync(x => x.CompanyId == company && x.IsActive &&
            (candidateIds.Contains(x.CandidateId) || candidateIds.Contains(x.OriginalCandidateId)), ct);

    public async Task RemoveCandidateProfileDetailsAsync(Guid company, Guid[] candidateIds, DateTime now, CancellationToken ct)
    {
        var applicationIds = await db.JobApplications.Where(x => x.CompanyId == company &&
                (candidateIds.Contains(x.CandidateId) || candidateIds.Contains(x.OriginalCandidateId)))
            .Select(x => x.Id).ToArrayAsync(ct);
        var offerIds = await db.JobOffers.Where(x => x.CompanyId == company &&
                (candidateIds.Contains(x.CandidateId) || applicationIds.Contains(x.ApplicationId)))
            .Select(x => x.Id).ToArrayAsync(ct);
        var fileKeys = await db.CandidateFiles.AsNoTracking()
            .Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId))
            .Select(x => x.StorageKey)
            .Concat(db.CandidateAssessmentAttachments.AsNoTracking()
                .Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId)).Select(x => x.StorageKey))
            .Concat(db.CandidateVerificationAttachments.AsNoTracking()
                .Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId)).Select(x => x.StorageKey))
            .Concat(db.JobOffers.AsNoTracking()
                .Where(x => x.CompanyId == company && (candidateIds.Contains(x.CandidateId) || applicationIds.Contains(x.ApplicationId)))
                .Where(x => x.DocumentStorageKey != null).Select(x => x.DocumentStorageKey!))
            .Distinct().ToArrayAsync(ct);
        foreach (var key in fileKeys) db.CandidateFileDeletions.Add(new CandidateFileDeletion(company, key, now));

        var interviews = await db.Interviews.Where(x => x.CompanyId == company && applicationIds.Contains(x.ApplicationId))
            .ToArrayAsync(ct);
        var interviewIds = interviews.Select(x => x.Id).ToArray();
        foreach (var interview in interviews) interview.RedactCandidateData(now);
        foreach (var evaluation in await db.InterviewEvaluations
                     .Where(x => x.CompanyId == company && interviewIds.Contains(x.InterviewId)).ToArrayAsync(ct))
            evaluation.RedactCandidateData();
        foreach (var application in await db.JobApplications
                     .Where(x => x.CompanyId == company && applicationIds.Contains(x.Id)).ToArrayAsync(ct))
            application.RedactCandidateData();
        foreach (var offer in await db.JobOffers
                     .Where(x => x.CompanyId == company && offerIds.Contains(x.Id)).ToArrayAsync(ct))
            offer.RedactCandidateData();

        await db.CandidateFiles.Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId)).ExecuteDeleteAsync(ct);
        await db.CandidateNotes.Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId)).ExecuteDeleteAsync(ct);
        await db.CandidateEvents.Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Reason, (string?)null)
                .SetProperty(x => x.RelatedCandidateId, (Guid?)null), ct);
        await db.CandidateAssessmentAttachments
            .Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId)).ExecuteDeleteAsync(ct);
        await db.CandidateVerificationAttachments
            .Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId)).ExecuteDeleteAsync(ct);
        await db.CandidateAssessments
            .Where(x => x.CompanyId == company && applicationIds.Contains(x.ApplicationId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Instructions, (string?)null)
                .SetProperty(x => x.Remarks, (string?)null), ct);
        await db.CandidateVerifications
            .Where(x => x.CompanyId == company && applicationIds.Contains(x.ApplicationId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ConsentEvidence,
                    x => x.ConsentEvidence == null ? null : "Redacted after candidate data disposal")
                .SetProperty(x => x.Findings, (string?)null), ct);
        await db.ApplicationActivities
            .Where(x => x.CompanyId == company && applicationIds.Contains(x.ApplicationId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Note, (string?)null), ct);
        await db.InterviewHistories
            .Where(x => x.CompanyId == company && interviewIds.Contains(x.InterviewId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Note, (string?)null), ct);
        await db.CandidateSelectionHistories
            .Where(x => x.CompanyId == company && applicationIds.Contains(x.ApplicationId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Justification, "[redacted]")
                .SetProperty(x => x.Note, (string?)null), ct);
        await db.JobOfferHistories
            .Where(x => x.CompanyId == company && offerIds.Contains(x.OfferId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Note, (string?)null), ct);
        await db.CareerAccessGrants
            .Where(x => x.CompanyId == company && applicationIds.Contains(x.ApplicationId!.Value) && x.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAtUtc, now), ct);
        await db.ApplicantCommunications
            .Where(x => x.CompanyId == company && candidateIds.Contains(x.CandidateId) &&
                x.SentAtUtc == null && x.SuppressedAtUtc == null && x.FailedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SuppressedAtUtc, now)
                .SetProperty(x => x.LeaseUntilUtc, (DateTime?)null), ct);
    }

    public Task<CandidateFileDeletion[]> PendingFileDeletionsAsync(DateTime now, int take, CancellationToken ct) =>
        db.CandidateFileDeletions.Where(x => x.NextAttemptAtUtc <= now).OrderBy(x => x.NextAttemptAtUtc)
            .ThenBy(x => x.Id).Take(take).ToArrayAsync(ct);

    public async Task CompleteFileDeletionAsync(Guid id, CancellationToken ct)
    {
        await db.CandidateFileDeletions.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
    }

    public async Task RetryFileDeletionAsync(Guid id, DateTime now, CancellationToken ct)
    {
        var item = await db.CandidateFileDeletions.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return;
        item.Retry(now);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<Guid> ProfileIds(Guid company, Guid candidate) => db.Candidates.Where(x => x.CompanyId == company &&
        (x.Id == candidate || x.MergedIntoId == candidate)).Select(x => x.Id);

    public Task<CandidateFile[]> FilesAsync(Guid company, Guid candidate, CancellationToken ct) =>
        db.CandidateFiles.AsNoTracking().Where(x => x.CompanyId == company && ProfileIds(company, candidate).Contains(x.CandidateId))
            .OrderByDescending(x => x.UploadedAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct);

    public Task<CandidateFile?> FileAsync(Guid company, Guid id, CancellationToken ct) =>
        db.CandidateFiles.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<CandidateNote[]> NotesAsync(Guid company, Guid candidate, bool confidential, CancellationToken ct) =>
        db.CandidateNotes.AsNoTracking().Where(x => x.CompanyId == company && (confidential || !x.Confidential) &&
            ProfileIds(company, candidate).Contains(x.CandidateId)).OrderByDescending(x => x.OccurredAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct);

    public Task<CandidateEvent[]> HistoryAsync(Guid company, Guid candidate, CancellationToken ct) =>
        db.CandidateEvents.AsNoTracking().Where(x => x.CompanyId == company && x.CandidateId == candidate)
            .OrderByDescending(x => x.OccurredAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct);

    public async Task<(JobApplication Application, string VacancyTitle)[]> ApplicationsAsync(Guid company, Guid candidate, CancellationToken ct)
    {
        var rows = await (from application in db.JobApplications.AsNoTracking()
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where application.CompanyId == company && (application.CandidateId == candidate || application.OriginalCandidateId == candidate)
            orderby application.SubmittedAtUtc descending, application.Id
            select new { Application = application, vacancy.Title }).ToArrayAsync(ct);
        return rows.Select(x => (x.Application, x.Title)).ToArray();
    }

    public Task<JobApplication[]> TrackedApplicationsAsync(Guid company, Guid candidate, CancellationToken ct) =>
        db.JobApplications.Where(x => x.CompanyId == company && x.CandidateId == candidate).ToArrayAsync(ct);

    public Task<JobApplication?> ApplicationReplayAsync(Guid company, Guid key, CancellationToken ct) =>
        db.JobApplications.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == company && x.SubmissionKey == key, ct);

    public Task<bool> HasActiveApplicationAsync(Guid company, Guid candidate, Guid vacancy, CancellationToken ct) =>
        db.JobApplications.AnyAsync(x => x.CompanyId == company && x.CandidateId == candidate && x.VacancyId == vacancy && x.IsActive, ct);

    public Task<bool> HasApplicationAsync(Guid company, Guid candidate, Guid vacancy, CancellationToken ct) =>
        db.JobApplications.AnyAsync(x => x.CompanyId == company && x.VacancyId == vacancy &&
            (x.CandidateId == candidate || x.OriginalCandidateId == candidate), ct);

    public void Add(Candidate candidate) => db.Candidates.Add(candidate);
    public void Add(CandidateFile file) => db.CandidateFiles.Add(file);
    public void Add(CandidateNote note) => db.CandidateNotes.Add(note);
    public void Add(CandidateEvent entry) => db.CandidateEvents.Add(entry);
    public void Add(ApplicantCommunication communication) => db.ApplicantCommunications.Add(communication);
    public void Add(CandidateFileDeletion deletion) => db.CandidateFileDeletions.Add(deletion);
    public void Add(JobApplication application) => db.JobApplications.Add(application);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);
}
