using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class ApplicationPipelineRepository(
    RecruitmentDbContext db,
    RecruitmentWriteTransaction transaction) : IApplicationPipelineRepository
{
    public async Task<PipelineApplicationRow[]> ListAsync(Guid company, Guid? assignedEmployee,
        PipelineFilter filter, DateTime? from, DateTime? until, CancellationToken ct)
    {
        var query = from application in db.JobApplications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where application.CompanyId == company
            select new { Application = application, Candidate = candidate, Vacancy = vacancy };
        if (assignedEmployee.HasValue) query = query.Where(row => row.Application.RecruiterEmployeeId == assignedEmployee);
        if (filter.VacancyId.HasValue) query = query.Where(row => row.Vacancy.Id == filter.VacancyId);
        if (filter.RecruiterId.HasValue) query = query.Where(row => row.Application.RecruiterEmployeeId == filter.RecruiterId);
        if (filter.StageId.HasValue) query = query.Where(row => row.Application.CurrentStageId == filter.StageId);
        if (filter.SourceId.HasValue) query = query.Where(row => row.Candidate.SourceId == filter.SourceId);
        if (from.HasValue) query = query.Where(row => row.Application.SubmittedAtUtc >= from.Value);
        if (until.HasValue) query = query.Where(row => row.Application.SubmittedAtUtc < until.Value);
        if (!filter.IncludeClosed) query = query.Where(row => row.Application.IsActive);
        var records = await query.OrderByDescending(row => row.Application.SubmittedAtUtc)
            .ThenBy(row => row.Application.Id).Skip(filter.Offset).Take(100).ToArrayAsync(ct);
        return records.Select(row => new PipelineApplicationRow(row.Application, row.Candidate, row.Vacancy)).ToArray();
    }

    public async Task<PipelineApplicationRow?> DetailAsync(Guid company, Guid id, CancellationToken ct)
    {
        var row = await (from application in db.JobApplications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where application.CompanyId == company && application.Id == id
            select new { Application = application, Candidate = candidate, Vacancy = vacancy })
            .SingleOrDefaultAsync(ct);
        return row is null ? null : new(row.Application, row.Candidate, row.Vacancy);
    }

    public async Task<PipelineApplicationRow?> LoadDetailAsync(Guid company, Guid id, CancellationToken ct)
    {
        var row = await (from application in db.JobApplications
            join candidate in db.Candidates on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where application.CompanyId == company && application.Id == id
            select new { Application = application, Candidate = candidate, Vacancy = vacancy })
            .SingleOrDefaultAsync(ct);
        return row is null ? null : new(row.Application, row.Candidate, row.Vacancy);
    }

    public Task<JobApplication?> LoadAsync(Guid company, Guid id, CancellationToken ct) =>
        db.JobApplications.SingleOrDefaultAsync(application => application.CompanyId == company && application.Id == id, ct);

    public Task<ApplicationActivity[]> ActivityAsync(Guid company, Guid application, CancellationToken ct) =>
        db.ApplicationActivities.AsNoTracking()
            .Where(item => item.CompanyId == company && item.ApplicationId == application)
            .OrderBy(item => item.OccurredAtUtc).ThenBy(item => item.Id).ToArrayAsync(ct);

    public Task<VacancyScreening?> ScreeningAsync(Guid company, Guid vacancy, bool track, CancellationToken ct) =>
        (track ? db.VacancyScreenings : db.VacancyScreenings.AsNoTracking())
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.VacancyId == vacancy, ct);

    public void Add(ApplicationActivity activity) => db.ApplicationActivities.Add(activity);
    public void Add(ApplicantCommunication communication) => db.ApplicantCommunications.Add(communication);
    public void Add(VacancyScreening screening) => db.VacancyScreenings.Add(screening);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);

    private IQueryable<PipelineApplicationRow> Rows(Guid company, Guid? assignedEmployee = null)
    {
        var query = from application in db.JobApplications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where application.CompanyId == company
            select new PipelineApplicationRow(application, candidate, vacancy);
        return assignedEmployee.HasValue
            ? query.Where(row => row.Application.RecruiterEmployeeId == assignedEmployee)
            : query;
    }
}
