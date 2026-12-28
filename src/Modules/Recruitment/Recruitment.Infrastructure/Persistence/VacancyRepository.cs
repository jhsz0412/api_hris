using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class VacancyRepository(RecruitmentDbContext db, RecruitmentWriteTransaction transaction) : IVacancyRepository
{
    public async Task<(Vacancy Vacancy, string RequisitionNumber)[]> ListAsync(Guid companyId, int offset, bool forPosting, CancellationToken ct)
    {
        var rows = await (from vacancy in db.Vacancies.AsNoTracking()
            join demand in db.ManpowerRequests.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where vacancy.CompanyId == companyId && (!forPosting || vacancy.Status != VacancyStatus.Cancelled && vacancy.Status != VacancyStatus.Filled)
            orderby vacancy.CreatedAtUtc descending, vacancy.Id
            select new { Vacancy = vacancy, demand.Number }).Skip(offset).Take(50).ToArrayAsync(ct);
        return rows.Select(row => (row.Vacancy, row.Number)).ToArray();
    }

    public async Task<(JobPosting Posting, Vacancy Vacancy)[]> PostingsAsync(Guid companyId, int offset, CancellationToken ct)
    {
        var rows = await (from posting in db.JobPostings.AsNoTracking()
            join vacancy in db.Vacancies.AsNoTracking() on new { posting.CompanyId, Id = posting.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where posting.CompanyId == companyId
            orderby posting.CreatedAtUtc descending, posting.Id
            select new { Posting = posting, Vacancy = vacancy }).Skip(offset).Take(50).ToArrayAsync(ct);
        return rows.Select(row => (row.Posting, row.Vacancy)).ToArray();
    }

    public Task<DemandOption[]> ApprovedDemandAsync(Guid companyId, CancellationToken ct) => db.ManpowerRequests.AsNoTracking()
        .Where(x => x.CompanyId == companyId && x.Status == ManpowerStatus.Approved && x.ApprovedHeadcount != null)
        .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id)
        .Select(x => new DemandOption(x.Id, x.Number, x.DepartmentId, x.PositionId, x.EmploymentTypeId,
            x.ApprovedHeadcount!.Value, x.ApprovedHeadcount.Value - (db.Vacancies.Where(v =>
                v.CompanyId == companyId && v.ManpowerRequestId == x.Id && v.Status != VacancyStatus.Cancelled)
                .Sum(v => (int?)v.Headcount) ?? 0), x.TargetHiringDate)).ToArrayAsync(ct);

    public async Task<int> AllocatedAsync(Guid companyId, Guid requestId, Guid exceptId, CancellationToken ct) =>
        await db.Vacancies.Where(x => x.CompanyId == companyId && x.ManpowerRequestId == requestId && x.Id != exceptId &&
            x.Status != VacancyStatus.Cancelled).SumAsync(x => (int?)x.Headcount, ct) ?? 0;

    public Task<Vacancy?> VacancyAsync(Guid companyId, Guid id, bool track, CancellationToken ct) =>
        (track ? db.Vacancies : db.Vacancies.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<Vacancy?> VacancyReplayAsync(Guid companyId, Guid key, CancellationToken ct) =>
        db.Vacancies.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == companyId && x.CreationKey == key, ct);

    public Task<JobPosting?> PostingAsync(Guid companyId, Guid id, bool track, CancellationToken ct) =>
        (track ? db.JobPostings : db.JobPostings.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<JobPosting?> PostingReplayAsync(Guid companyId, Guid key, CancellationToken ct) =>
        db.JobPostings.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == companyId && x.CreationKey == key, ct);

    public async Task<VacancyHistory[]> HistoryAsync(Guid companyId, Guid id, Guid? postingId, CancellationToken ct)
    {
        var rows = await db.VacancyHistories.AsNoTracking().Where(x => x.CompanyId == companyId && x.VacancyId == id && x.PostingId == postingId)
            .OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id).ToArrayAsync(ct);
        return rows.Select(x => x with { OccurredAtUtc = DateTime.SpecifyKind(x.OccurredAtUtc, DateTimeKind.Utc) }).ToArray();
    }

    public void Add(Vacancy vacancy) => db.Vacancies.Add(vacancy);
    public void Add(JobPosting posting) => db.JobPostings.Add(posting);
    public void Add(VacancyHistory history) => db.VacancyHistories.Add(history);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);
}
