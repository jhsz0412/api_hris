using Approvals.Domain;
using Microsoft.EntityFrameworkCore;

namespace Approvals.Infrastructure.Persistence;

public sealed record ApprovalSupervisorRoute(Guid SupervisorId, string SupervisorEmployeeNumber, Guid[] EmployeeIds);

public sealed class ApprovalWorkflowSeeder(ApprovalsDbContext db)
{
    public async Task SeedAsync(Guid companyId, DateOnly effectiveFrom, DateTime nowUtc,
        IReadOnlyCollection<ApprovalSupervisorRoute> routes, CancellationToken ct = default)
    {
        if (routes.Count == 0) return;

        var repository = new ApprovalWorkflowRepository(db, new ApprovalWriteTransaction(db));
        await repository.WriteAsync(companyId, async () =>
        {
            var configuredTypeIds = (await db.Workflows.AsNoTracking().Where(workflow => workflow.CompanyId == companyId)
                .Select(workflow => workflow.ApplicationTypeId).Distinct().ToArrayAsync(ct)).ToHashSet();
            var types = await db.ApplicationTypes.AsNoTracking()
                .Where(type => type.IsEnabled && (type.Code == "LEAVE" || type.Code == "CHANGE_SCHEDULE")).ToArrayAsync(ct);

            foreach (var type in types)
            {
                // Existing workflow history means the company has already configured this application type.
                if (configuredTypeIds.Contains(type.Id)) continue;

                foreach (var route in routes)
                {
                    var workflow = ApprovalWorkflow.Create(companyId, type, $"SUPERVISOR-{route.SupervisorId:N}",
                        $"{type.Name} Approval - {route.SupervisorEmployeeNumber}", version: 1,
                        ApprovalMode.Sequential, maximumLevels: 1, ApprovalCoverageMode.Employees, isActive: false,
                        effectiveFrom, effectiveTo: null,
                        [new ApprovalLevelDefinition(1, "Direct Supervisor", ApprovalCompletionRule.AnyOne, [route.SupervisorId])],
                        route.EmployeeIds, nowUtc);
                    repository.Add(workflow);
                    repository.Add(new ApprovalAuditEvent(companyId, ApprovalEventType.WorkflowCreated,
                        Guid.NewGuid(), nowUtc, workflowId: workflow.Id));
                }
            }

            return true;
        }, ct);
    }
}
