using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class RecruitmentSelectionRepository(RecruitmentDbContext db, RecruitmentWriteTransaction transaction)
    : IRecruitmentSelectionRepository
{
    public async Task<SelectionVacancyRow[]> VacanciesAsync(Guid company, CancellationToken ct)
    {
        var rows = await (from vacancy in db.Vacancies.AsNoTracking()
            join demand in db.ManpowerRequests.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where vacancy.CompanyId == company &&
                (vacancy.Status == VacancyStatus.Open || vacancy.Status == VacancyStatus.OnHold)
            orderby vacancy.CreatedAtUtc descending, vacancy.Id
            select new { Vacancy = vacancy, ManpowerRequest = demand }).ToArrayAsync(ct);
        return rows.Select(row => new SelectionVacancyRow(row.Vacancy, row.ManpowerRequest)).ToArray();
    }

    public async Task<SelectionApplicantRow[]> ApplicantsAsync(Guid company, Guid vacancyId, Guid? assignedEmployee, CancellationToken ct)
    {
        var rows = await (from application in db.JobApplications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in db.ManpowerRequests.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where application.CompanyId == company && application.VacancyId == vacancyId && application.IsActive &&
                candidate.Disposition == CandidateDisposition.Active && candidate.RecruitmentConsent &&
                (!assignedEmployee.HasValue || application.RecruiterEmployeeId == assignedEmployee ||
                    vacancy.HiringManagerId == assignedEmployee)
            orderby application.SubmittedAtUtc, application.Id
            select new SelectionApplicantJoin(application, candidate, vacancy, demand)).ToArrayAsync(ct);
        return rows.Select(ToApplicant).ToArray();
    }

    public async Task<SelectionApplicantRow?> ApplicantAsync(Guid company, Guid applicationId, bool track, CancellationToken ct)
    {
        var applications = track ? db.JobApplications : db.JobApplications.AsNoTracking();
        var candidates = track ? db.Candidates : db.Candidates.AsNoTracking();
        var vacancies = track ? db.Vacancies : db.Vacancies.AsNoTracking();
        var demands = track ? db.ManpowerRequests : db.ManpowerRequests.AsNoTracking();
        var row = await (from application in applications
            join candidate in candidates on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in vacancies on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in demands on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where application.CompanyId == company && application.Id == applicationId
            select new SelectionApplicantJoin(application, candidate, vacancy, demand)).SingleOrDefaultAsync(ct);
        return row is null ? null : ToApplicant(row);
    }

    public async Task<CandidateSelectionRow[]> ListAsync(Guid company, Guid vacancyId, Guid? assignedEmployee, int offset, CancellationToken ct)
    {
        var ids = await (from selection in db.CandidateSelections.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { selection.CompanyId, Id = selection.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where selection.CompanyId == company && application.VacancyId == vacancyId &&
                (!assignedEmployee.HasValue || application.RecruiterEmployeeId == assignedEmployee ||
                    vacancy.HiringManagerId == assignedEmployee)
            orderby selection.CreatedAtUtc descending, selection.Id
            select selection.Id).Skip(offset).Take(100).ToArrayAsync(ct);
        if (ids.Length == 0) return [];
        var rows = await (from selection in db.CandidateSelections.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { selection.CompanyId, Id = selection.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in db.ManpowerRequests.AsNoTracking() on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where selection.CompanyId == company && ids.Contains(selection.Id)
            orderby selection.CreatedAtUtc descending, selection.Id
            select new SelectionJoin(selection, application, candidate, vacancy, demand)).ToArrayAsync(ct);
        return rows.Select(row => row.ToRow()).ToArray();
    }

    public async Task<CandidateSelectionRow?> LoadAsync(Guid company, Guid selectionId, bool track, CancellationToken ct)
    {
        var selections = track ? db.CandidateSelections : db.CandidateSelections.AsNoTracking();
        var applications = track ? db.JobApplications : db.JobApplications.AsNoTracking();
        var candidates = track ? db.Candidates : db.Candidates.AsNoTracking();
        var vacancies = track ? db.Vacancies : db.Vacancies.AsNoTracking();
        var demands = track ? db.ManpowerRequests : db.ManpowerRequests.AsNoTracking();
        var row = await (from selection in selections
            join application in applications on new { selection.CompanyId, Id = selection.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in candidates on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in vacancies on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            join demand in demands on new { vacancy.CompanyId, Id = vacancy.ManpowerRequestId }
                equals new { demand.CompanyId, demand.Id }
            where selection.CompanyId == company && selection.Id == selectionId
            select new SelectionJoin(selection, application, candidate, vacancy, demand)).SingleOrDefaultAsync(ct);
        return row?.ToRow();
    }

    public Task<CandidateSelection?> ForApplicationAsync(Guid company, Guid applicationId, bool track, CancellationToken ct) =>
        (track ? db.CandidateSelections : db.CandidateSelections.AsNoTracking())
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.ApplicationId == applicationId, ct);

    public Task<CandidateSelection[]> ForApplicationsAsync(Guid company, Guid[] applicationIds, CancellationToken ct) =>
        applicationIds.Length == 0 ? Task.FromResult(Array.Empty<CandidateSelection>()) :
            db.CandidateSelections.AsNoTracking().Where(item => item.CompanyId == company &&
                applicationIds.Contains(item.ApplicationId)).ToArrayAsync(ct);

    public Task<CandidateSelectionHistory[]> HistoryAsync(Guid company, Guid selectionId, CancellationToken ct) =>
        db.CandidateSelectionHistories.AsNoTracking().Where(item => item.CompanyId == company && item.SelectionId == selectionId)
            .OrderBy(item => item.OccurredAtUtc).ThenBy(item => item.Id).ToArrayAsync(ct);

    public Task<bool> HasReceiptAsync(Guid company, Guid eventId, CancellationToken ct) =>
        db.CandidateSelectionReceipts.AnyAsync(item => item.CompanyId == company && item.EventId == eventId, ct);

    public Task<CandidateSelectionApprovalQueueItem[]> DueApprovalsAsync(DateTime now, int limit, CancellationToken ct) =>
        db.CandidateSelections.AsNoTracking().Where(item => item.Status == CandidateSelectionStatus.PendingApproval &&
                item.NextAttemptUtc <= now)
            .OrderBy(item => item.NextAttemptUtc).ThenBy(item => item.Id).Take(limit)
            .Select(item => new CandidateSelectionApprovalQueueItem(item.CompanyId, item.Id)).ToArrayAsync(ct);

    public void Add(CandidateSelection selection) => db.CandidateSelections.Add(selection);
    public void Add(CandidateSelectionHistory history) => db.CandidateSelectionHistories.Add(history);
    public void Add(CandidateSelectionOutcomeReceipt receipt) => db.CandidateSelectionReceipts.Add(receipt);
    public void Add(ApplicationActivity activity) => db.ApplicationActivities.Add(activity);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);

    private static SelectionApplicantRow ToApplicant(SelectionApplicantJoin row) =>
        new(row.Application, row.Candidate, row.Vacancy, row.ManpowerRequest);

    private sealed record SelectionApplicantJoin(JobApplication Application, Candidate Candidate, Vacancy Vacancy,
        ManpowerRequest ManpowerRequest);

    private sealed record SelectionJoin(CandidateSelection Selection, JobApplication Application, Candidate Candidate,
        Vacancy Vacancy, ManpowerRequest ManpowerRequest)
    {
        public CandidateSelectionRow ToRow() => new(Selection, new(Application, Candidate, Vacancy, ManpowerRequest));
    }
}
