using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Recruitment.Application;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class RecruitmentSettingsRepository(RecruitmentDbContext db) : IRecruitmentSettingsRepository
{
    public Task<RecruitmentReference[]> ListReferencesAsync(Guid companyId, ReferenceKind kind, CancellationToken ct) =>
        db.References.AsNoTracking().Where(x => x.CompanyId == companyId && x.Kind == kind)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<RecruitmentPipeline[]> ListPipelinesAsync(Guid companyId, CancellationToken ct) =>
        db.Pipelines.AsNoTracking().Where(x => x.CompanyId == companyId).Include(x => x.Stages)
            .OrderBy(x => x.Name).ThenBy(x => x.Code).ToArrayAsync(ct);

    public Task<RecruitmentReference?> LoadReferenceAsync(Guid companyId, ReferenceKind kind, Guid id, CancellationToken ct) =>
        db.References.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Kind == kind && x.Id == id, ct);

    public Task<RecruitmentPipeline?> LoadPipelineAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Pipelines.Include(x => x.Stages).SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<RecruitmentReference[]> LoadStagesAsync(Guid companyId, Guid[] ids, CancellationToken ct) =>
        db.References.AsNoTracking().Where(x => x.CompanyId == companyId && x.Kind == ReferenceKind.Stage && ids.Contains(x.Id)).ToArrayAsync(ct);

    public Task<bool> IsInActivePipelineAsync(Guid companyId, Guid stageId, CancellationToken ct) =>
        db.Pipelines.AnyAsync(x => x.CompanyId == companyId && x.IsActive && x.Stages.Any(s => s.StageId == stageId), ct);

    public void Add(RecruitmentReference reference) => db.References.Add(reference);
    public void Add(RecruitmentPipeline pipeline) => db.Pipelines.Add(pipeline);

    public async Task<T> WriteAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        // Keep validation of active stage references and stage deactivation consistent across concurrent writers.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var result = await action();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error is SqlException { Number: 1205 } or DbUpdateException { InnerException: SqlException { Number: 1205 } })
        {
            throw new InvalidOperationException("Recruitment settings changed concurrently. Reload and try again.", error);
        }
    }
}
