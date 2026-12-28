using EmployeeRelations.Application;
using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class InvestigationRepository(
    EmployeeRelationsDbContext db,
    EmployeeRelationsWriteTransaction transaction) : IInvestigationRepository
{
    public Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct) =>
        transaction.RunAsync(companyId, resource, change, ct);
    public Task<InvestigationRecord[]> ListAsync(Guid companyId, Guid? caseId, CancellationToken ct) =>
        db.Investigations.AsNoTracking().Include(x => x.Findings).Include(x => x.Evidence)
            .Where(x => x.CompanyId == companyId && (!caseId.HasValue || x.CaseId == caseId))
            .OrderByDescending(x => x.StartedDate).ToArrayAsync(ct);
    public Task<InvestigationRecord?> GetAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<InvestigationRecord> query = db.Investigations.Include(x => x.Findings).Include(x => x.Evidence);
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }
    public void Add(InvestigationRecord item) => db.Investigations.Add(item);
    public void AddFinding(InvestigationFinding finding) => db.InvestigationFindings.Add(finding);
    public void AddEvidence(InvestigationEvidence evidence) => db.InvestigationEvidence.Add(evidence);
    public Task<NoticeOfDecision[]> ListDecisionsAsync(Guid companyId, Guid? caseId, CancellationToken ct) =>
        db.NoticesOfDecision.AsNoTracking()
            .Where(x => x.CompanyId == companyId && (!caseId.HasValue || x.CaseId == caseId))
            .OrderByDescending(x => x.CreatedAtUtc).ToArrayAsync(ct);
    public Task<NoticeOfDecision?> GetDecisionAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        IQueryable<NoticeOfDecision> query = db.NoticesOfDecision;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    }
    public Task<bool> DecisionNumberExistsAsync(Guid companyId, string normalizedNumber, Guid? exceptId, CancellationToken ct) =>
        db.NoticesOfDecision.AnyAsync(x => x.CompanyId == companyId && x.NormalizedDecisionNumber == normalizedNumber &&
            (exceptId == null || x.Id != exceptId), ct);
    public void AddDecision(NoticeOfDecision decision) => db.NoticesOfDecision.Add(decision);
}
