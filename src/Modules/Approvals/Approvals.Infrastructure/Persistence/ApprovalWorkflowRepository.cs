using System.Data;
using Approvals.Application;
using Approvals.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Approvals.Infrastructure.Persistence;

internal sealed class ApprovalWorkflowRepository(ApprovalsDbContext db) : IApprovalWorkflowRepository
{
    public async Task<T> WriteAsync<T>(Guid companyId, Func<Task<T>> change, CancellationToken ct)
    {
        // Keep overlap checks and writes in one serializable transaction. Concurrent writers cannot both publish.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        try
        {
            if (transaction is not null)
            {
                // Acquire before reading revisions so competing writers evaluate the committed result in order.
                var resource = $"Approvals.WorkflowManagement:{companyId:D}";
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DECLARE @result int;
                    EXEC @result = sys.sp_getapplock @Resource = {resource},
                        @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                    IF @result < 0 THROW 51001, 'Approval workflow lock unavailable.', 1;
                    """, ct);
            }

            var result = await change();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 or 51001 })
        {
            throw new InvalidOperationException("A concurrent workflow change interrupted the operation. Reload and try again.", error);
        }
    }

    public Task<ApprovalApplicationType[]> ApplicationTypesAsync(CancellationToken ct) =>
        db.ApplicationTypes.AsNoTracking().OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<ApprovalApplicationType?> ApplicationTypeAsync(string code, CancellationToken ct) =>
        db.ApplicationTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Code == code, ct);

    public Task<ApprovalWorkflowSummary[]> ListAsync(Guid companyId, CancellationToken ct) =>
        (from workflow in Current(companyId)
         join type in db.ApplicationTypes on workflow.ApplicationTypeId equals type.Id
         orderby type.Name, workflow.Name, workflow.Code
         select new ApprovalWorkflowSummary(workflow.WorkflowKey, type.Code, workflow.Code, workflow.Name,
             workflow.Version, workflow.ApprovalMode, workflow.CoverageMode, workflow.IsActive, workflow.EffectiveFrom,
             workflow.EffectiveTo)).ToArrayAsync(ct);

    public Task<ApprovalWorkflow?> CurrentAsync(Guid companyId, Guid id, bool track, CancellationToken ct)
    {
        var query = Current(companyId);
        return IncludeDetails(track ? query : query.AsNoTracking()).SingleOrDefaultAsync(x => x.WorkflowKey == id, ct);
    }

    public Task<bool> CodeExistsAsync(Guid companyId, Guid applicationTypeId, string code, CancellationToken ct) =>
        db.Workflows.AnyAsync(x => x.CompanyId == companyId && x.ApplicationTypeId == applicationTypeId && x.Code == code, ct);

    public Task<ApprovalWorkflow[]> ActiveAsync(Guid companyId, Guid applicationTypeId, DateOnly? date, CancellationToken ct)
    {
        var query = Current(companyId).AsNoTracking().Where(x => x.ApplicationTypeId == applicationTypeId && x.IsActive)
            .Include(x => x.Coverage);
        if (date is not DateOnly businessDate) return query.ToArrayAsync(ct);
        return IncludeDetails(query.Where(x => x.EffectiveFrom <= businessDate &&
            (x.EffectiveTo == null || x.EffectiveTo >= businessDate))).ToArrayAsync(ct);
    }

    public void Add(ApprovalWorkflow workflow) => db.Workflows.Add(workflow);
    public void Add(ApprovalAuditEvent auditEvent) => db.AuditEvents.Add(auditEvent);

    private IQueryable<ApprovalWorkflow> Current(Guid companyId) =>
        db.Workflows.Where(x => x.CompanyId == companyId && !x.IsArchived &&
            !db.Workflows.Any(later => later.CompanyId == companyId && later.WorkflowKey == x.WorkflowKey && later.Version > x.Version));

    private static IQueryable<ApprovalWorkflow> IncludeDetails(IQueryable<ApprovalWorkflow> query) =>
        query.Include(x => x.Coverage).Include(x => x.Levels).ThenInclude(x => x.Approvers).AsSingleQuery();
}
