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
    public void Add(JobApplication application) => db.JobApplications.Add(application);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);
}
