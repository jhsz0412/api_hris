using Microsoft.EntityFrameworkCore;
using BuildingBlocks.Infrastructure;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class RecruitmentAssessmentRepository(RecruitmentDbContext db, RecruitmentWriteTransaction transaction)
    : IRecruitmentAssessmentRepository
{
    public async Task<CandidateAssessmentRow[]> AssessmentsAsync(Guid company, CandidateAssessmentFilter filter, CancellationToken ct)
    {
        var query = db.CandidateAssessments.AsNoTracking().Where(item => item.CompanyId == company);
        if (filter.Status.HasValue) query = query.Where(item => item.Status == filter.Status);
        var ids = await query.OrderByDescending(item => item.CreatedAtUtc).ThenBy(item => item.Id)
            .Skip(filter.Offset).Take(100).Select(item => item.Id).ToArrayAsync(ct);
        if (ids.Length == 0) return [];
        var rows = await (from assessment in db.CandidateAssessments.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { assessment.CompanyId, Id = assessment.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where assessment.CompanyId == company && ids.Contains(assessment.Id)
            select new { Assessment = assessment, Application = application, Candidate = candidate, Vacancy = vacancy })
            .ToArrayAsync(ct);
        return rows.Select(row => new CandidateAssessmentRow(row.Assessment, row.Application, row.Candidate, row.Vacancy)).ToArray();
    }

    public Task<CandidateAssessment[]> AssessmentsForApplicationsAsync(Guid company, Guid[] applicationIds, CancellationToken ct) =>
        applicationIds.Length == 0 ? Task.FromResult(Array.Empty<CandidateAssessment>()) :
            db.CandidateAssessments.AsNoTracking().Where(item => item.CompanyId == company &&
                applicationIds.Contains(item.ApplicationId)).OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Id).ToArrayAsync(ct);

    public async Task<CandidateAssessmentRow?> AssessmentDetailAsync(Guid company, Guid id, CancellationToken ct)
    {
        var row = await (from assessment in db.CandidateAssessments.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { assessment.CompanyId, Id = assessment.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where assessment.CompanyId == company && assessment.Id == id
            select new { Assessment = assessment, Application = application, Candidate = candidate, Vacancy = vacancy })
            .SingleOrDefaultAsync(ct);
        return row is null ? null : new(row.Assessment, row.Application, row.Candidate, row.Vacancy);
    }

    public Task<CandidateAssessment?> AssessmentAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.CandidateAssessments : db.CandidateAssessments.AsNoTracking())
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.Id == id, ct);

    public Task<CandidateAssessmentAttachment[]> AssessmentAttachmentsAsync(Guid company, Guid[] ids, CancellationToken ct) =>
        db.CandidateAssessmentAttachments.AsNoTracking()
            .Where(item => item.CompanyId == company && ids.Contains(item.AssessmentId))
            .OrderBy(item => item.UploadedAtUtc).ThenBy(item => item.Id).ToArrayAsync(ct);

    public Task<CandidateAssessmentAttachment?> AssessmentAttachmentAsync(Guid company, Guid id, Guid attachmentId, CancellationToken ct) =>
        db.CandidateAssessmentAttachments.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.AssessmentId == id && item.Id == attachmentId, ct);

    public async Task<CandidateVerificationRow[]> VerificationsAsync(Guid company, CandidateVerificationFilter filter, CancellationToken ct)
    {
        var query = db.CandidateVerifications.AsNoTracking().Where(item => item.CompanyId == company);
        if (filter.Status.HasValue) query = query.Where(item => item.Status == filter.Status);
        var ids = await query.OrderByDescending(item => item.CreatedAtUtc).ThenBy(item => item.Id)
            .Skip(filter.Offset).Take(100).Select(item => item.Id).ToArrayAsync(ct);
        if (ids.Length == 0) return [];
        var rows = await (from verification in db.CandidateVerifications.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { verification.CompanyId, Id = verification.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where verification.CompanyId == company && ids.Contains(verification.Id)
            select new { Verification = verification, Application = application, Candidate = candidate, Vacancy = vacancy })
            .ToArrayAsync(ct);
        return rows.Select(row => new CandidateVerificationRow(row.Verification, row.Application, row.Candidate, row.Vacancy)).ToArray();
    }

    public Task<CandidateVerification[]> VerificationsForApplicationsAsync(Guid company, Guid[] applicationIds, CancellationToken ct) =>
        applicationIds.Length == 0 ? Task.FromResult(Array.Empty<CandidateVerification>()) :
            db.CandidateVerifications.AsNoTracking().Where(item => item.CompanyId == company &&
                applicationIds.Contains(item.ApplicationId)).OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Id).ToArrayAsync(ct);

    public async Task<CandidateVerificationRow?> VerificationDetailAsync(Guid company, Guid id, CancellationToken ct)
    {
        var row = await (from verification in db.CandidateVerifications.AsNoTracking()
            join application in db.JobApplications.AsNoTracking() on new { verification.CompanyId, Id = verification.ApplicationId }
                equals new { application.CompanyId, application.Id }
            join candidate in db.Candidates.AsNoTracking() on new { application.CompanyId, Id = application.CandidateId }
                equals new { candidate.CompanyId, candidate.Id }
            join vacancy in db.Vacancies.AsNoTracking() on new { application.CompanyId, Id = application.VacancyId }
                equals new { vacancy.CompanyId, vacancy.Id }
            where verification.CompanyId == company && verification.Id == id
            select new { Verification = verification, Application = application, Candidate = candidate, Vacancy = vacancy })
            .SingleOrDefaultAsync(ct);
        return row is null ? null : new(row.Verification, row.Application, row.Candidate, row.Vacancy);
    }

    public Task<CandidateVerification?> VerificationAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.CandidateVerifications : db.CandidateVerifications.AsNoTracking())
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.Id == id, ct);

    public Task<CandidateVerificationAttachment[]> VerificationAttachmentsAsync(Guid company, Guid[] ids, CancellationToken ct) =>
        db.CandidateVerificationAttachments.AsNoTracking()
            .Where(item => item.CompanyId == company && ids.Contains(item.VerificationId))
            .OrderBy(item => item.UploadedAtUtc).ThenBy(item => item.Id).ToArrayAsync(ct);

    public Task<CandidateVerificationAttachment?> VerificationAttachmentAsync(Guid company, Guid id, Guid attachmentId, CancellationToken ct) =>
        db.CandidateVerificationAttachments.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == company && item.VerificationId == id && item.Id == attachmentId, ct);

    public Task RecordAttachmentAccessAsync(Guid company, Guid actor, string entity, Guid id, CancellationToken ct) =>
        transaction.RunAsync(() =>
        {
            db.AuditLogs.Add(new AuditEntry
            {
                CompanyId = company,
                ActorUserId = actor,
                Entity = entity,
                RecordKey = id.ToString(),
                Action = "SensitiveAttachmentAccessed",
                Fields = null
            });
            return Task.FromResult(true);
        }, ct);

    public void Add(CandidateAssessment assessment) => db.CandidateAssessments.Add(assessment);
    public void Add(CandidateAssessmentAttachment attachment) => db.CandidateAssessmentAttachments.Add(attachment);
    public void Add(CandidateVerification verification) => db.CandidateVerifications.Add(verification);
    public void Add(CandidateVerificationAttachment attachment) => db.CandidateVerificationAttachments.Add(attachment);
    public Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct) => transaction.RunAsync(action, ct);
}
