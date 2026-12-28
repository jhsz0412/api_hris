using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class InterviewRepository(RecruitmentDbContext db, RecruitmentWriteTransaction transaction) : IInterviewRepository
{
    public async Task<InterviewRow[]> ListAsync(Guid company, Guid? interviewer, DateTimeOffset? from,
        DateTimeOffset? until, InterviewStatus? status, int offset, CancellationToken ct)
    {
        var query = db.Interviews.AsNoTracking().Where(item => item.CompanyId == company);
        if (interviewer.HasValue)
            query = query.Where(interview => db.InterviewParticipants.Any(item =>
                item.CompanyId == company && item.InterviewId == interview.Id && item.EmployeeId == interviewer));
        if (from.HasValue) query = query.Where(item => item.StartsAtUtc >= from.Value);
        if (until.HasValue) query = query.Where(item => item.StartsAtUtc < until.Value);
        if (status.HasValue) query = query.Where(item => item.Status == status.Value);
        var ids = await query.OrderBy(item => item.StartsAtUtc).ThenBy(item => item.Id)
            .Skip(offset).Take(100).Select(item => item.Id).ToArrayAsync(ct);
        return await WithParticipantsAsync(company, await RowsByIdsAsync(company, ids, ct), ct);
    }

    public async Task<InterviewRow?> DetailAsync(Guid company, Guid id, CancellationToken ct)
    {
        var rows = await WithParticipantsAsync(company, await RowsByIdsAsync(company, [id], ct), ct);
        return rows.SingleOrDefault();
    }

    public Task<Interview?> LoadAsync(Guid company, Guid id, CancellationToken ct) =>
        db.Interviews.SingleOrDefaultAsync(item => item.CompanyId == company && item.Id == id, ct);

    public Task<InterviewScorecardTemplate[]> TemplatesAsync(Guid company, bool activeOnly, CancellationToken ct)
    {
        var query = db.InterviewScorecardTemplates.AsNoTracking().Where(item => item.CompanyId == company);
        if (activeOnly) query = query.Where(item => item.IsActive);
        return query.OrderBy(item => item.Name).ThenBy(item => item.Id).ToArrayAsync(ct);
    }

    public Task<InterviewScorecardTemplate?> TemplateAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.InterviewScorecardTemplates : db.InterviewScorecardTemplates.AsNoTracking())
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.Id == id, ct);

    public Task<InterviewEvaluation?> EvaluationAsync(Guid company, Guid interview, Guid evaluator, bool track, CancellationToken ct) =>
        (track ? db.InterviewEvaluations : db.InterviewEvaluations.AsNoTracking())
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.InterviewId == interview &&
                item.EvaluatorEmployeeId == evaluator, ct);

    public Task<InterviewEvaluation[]> EvaluationsAsync(Guid company, Guid interview, CancellationToken ct) =>
        db.InterviewEvaluations.AsNoTracking().Where(item => item.CompanyId == company && item.InterviewId == interview)
            .OrderBy(item => item.EvaluatorEmployeeId).ToArrayAsync(ct);

    public async Task<InterviewSelectionEvaluation[]> SelectionEvaluationsAsync(Guid company, Guid[] applicationIds,
        CancellationToken ct)
    {
        if (applicationIds.Length == 0) return [];
        var rows = await (from evaluation in db.InterviewEvaluations.AsNoTracking()
            join interview in db.Interviews.AsNoTracking() on new { evaluation.CompanyId, evaluation.InterviewId }
                equals new { interview.CompanyId, InterviewId = interview.Id }
            where evaluation.CompanyId == company && evaluation.Status == InterviewEvaluationStatus.Submitted &&
                evaluation.Recommendation.HasValue && applicationIds.Contains(interview.ApplicationId)
            select new { interview.ApplicationId, Evaluation = evaluation }).ToArrayAsync(ct);
        return rows.Select(row =>
        {
            var ratings = row.Evaluation.Ratings();
            return new InterviewSelectionEvaluation(row.ApplicationId, row.Evaluation.Recommendation!.Value,
                ratings.Length == 0 ? 0 : ratings.Average(rating => (decimal)rating.Score));
        }).ToArray();
    }

    public Task<InterviewSelectionRow[]> SelectionInterviewsAsync(Guid company, Guid[] applicationIds, CancellationToken ct) =>
        applicationIds.Length == 0 ? Task.FromResult(Array.Empty<InterviewSelectionRow>()) :
            db.Interviews.AsNoTracking().Where(item => item.CompanyId == company &&
                applicationIds.Contains(item.ApplicationId))
                .Select(item => new InterviewSelectionRow(item.ApplicationId, item.Status)).ToArrayAsync(ct);

    public Task<InterviewHistory[]> HistoryAsync(Guid company, Guid interview, CancellationToken ct) =>
        db.InterviewHistories.AsNoTracking().Where(item => item.CompanyId == company && item.InterviewId == interview)
            .OrderBy(item => item.OccurredAtUtc).ThenBy(item => item.Id).ToArrayAsync(ct);

    public Task<Guid[]> ParticipantsAsync(Guid company, Guid interview, CancellationToken ct) =>
        db.InterviewParticipants.AsNoTracking().Where(item => item.CompanyId == company && item.InterviewId == interview)
            .Select(item => item.EmployeeId).ToArrayAsync(ct);

    public Task<bool> HasRoundAsync(Guid company, Guid application, int round, CancellationToken ct) =>
        db.Interviews.AnyAsync(item => item.CompanyId == company && item.ApplicationId == application && item.Round == round, ct);

    public Task<bool> HasConflictAsync(Guid company, Guid[] interviewers, DateTimeOffset startsAtUtc,
        DateTimeOffset endsAtUtc, Guid? exceptInterview, CancellationToken ct) =>
        (from participant in db.InterviewParticipants
         join interview in db.Interviews on new { participant.CompanyId, participant.InterviewId }
             equals new { interview.CompanyId, InterviewId = interview.Id }
         where participant.CompanyId == company && interviewers.Contains(participant.EmployeeId) &&
             interview.Status != InterviewStatus.Cancelled && interview.Status != InterviewStatus.Completed &&
             (!exceptInterview.HasValue || interview.Id != exceptInterview.Value) &&
             interview.StartsAtUtc < endsAtUtc && startsAtUtc < interview.EndsAtUtc
         select participant.EmployeeId).AnyAsync(ct);

    public void Add(Interview interview) => db.Interviews.Add(interview);
    public void Add(InterviewParticipant participant) => db.InterviewParticipants.Add(participant);
    public void Add(InterviewHistory history) => db.InterviewHistories.Add(history);
    public void Add(ApplicantCommunication communication) => db.ApplicantCommunications.Add(communication);
    public void Add(InterviewEvaluation evaluation) => db.InterviewEvaluations.Add(evaluation);
    public void Add(InterviewScorecardTemplate template) => db.InterviewScorecardTemplates.Add(template);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);

    private async Task<InterviewRow[]> RowsByIdsAsync(Guid company, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var rows = await (from interview in db.Interviews.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { interview.CompanyId, Id = interview.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where interview.CompanyId == company && ids.Contains(interview.Id)
            select new { Interview = interview, Application = application, Candidate = candidate, Vacancy = vacancy })
            .ToArrayAsync(ct);
        return rows.Select(row => new InterviewRow(row.Interview, row.Application, row.Candidate, row.Vacancy, [])).ToArray();
    }

    private async Task<InterviewRow[]> WithParticipantsAsync(Guid company, InterviewRow[] rows, CancellationToken ct)
    {
        if (rows.Length == 0) return rows;
        var ids = rows.Select(row => row.Interview.Id).ToArray();
        var participants = await db.InterviewParticipants.AsNoTracking()
            .Where(item => item.CompanyId == company && ids.Contains(item.InterviewId))
            .Select(item => new { item.InterviewId, item.EmployeeId }).ToArrayAsync(ct);
        var grouped = participants.GroupBy(item => item.InterviewId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.EmployeeId).OrderBy(id => id).ToArray());
        return rows.Select(row => row with { ParticipantIds = grouped.GetValueOrDefault(row.Interview.Id, []) }).ToArray();
    }
}
