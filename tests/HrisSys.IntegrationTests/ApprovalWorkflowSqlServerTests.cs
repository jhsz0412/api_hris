using Approvals.Application;
using Approvals.Domain;
using Approvals.Infrastructure;
using Approvals.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class ApprovalWorkflowSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task PhaseOneUpgradeRetainsRevisionIdsAndConcurrentActivationsCannotOverlap()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_WorkflowTest_"
            + Guid.NewGuid().ToString("N");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:HrisSys"] = connection }).Build();
        var collection = new ServiceCollection();
        collection.AddOrganizationInfrastructure(configuration);
        collection.AddApprovalsInfrastructure(configuration);
        collection.AddSingleton<ICompanyContext, TestCompany>();
        collection.AddSingleton<IApprovalAccess, TestAccess>();
        collection.AddSingleton(TimeProvider.System);
        await using var provider = collection.BuildServiceProvider();
        await using var setup = provider.CreateAsyncScope();
        var db = setup.ServiceProvider.GetRequiredService<ApprovalsDbContext>();
        var organization = setup.ServiceProvider.GetRequiredService<OrganizationDbContext>();
        var companyId = Company.DefaultId;
        var employeeId = OrganizationSeeder.DefaultEmployeeId;
        var early = Guid.NewGuid();
        var later = Guid.NewGuid();
        var separate = Guid.NewGuid();
        var overtime = ApprovalApplicationType.Registered.Single(x => x.Code == "OVERTIME").Id;
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);

        try
        {
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            await db.GetService<IMigrator>().MigrateAsync("20261227140901_InitialApprovals");

            foreach (var (id, code, version) in new[] { (early, "LEGACY", 1), (later, "LEGACY", 2), (separate, "OTHER", 1) })
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO [Approvals].[Workflows]
                        ([Id], [CompanyId], [ApplicationTypeId], [Code], [Name], [Version], [ApprovalMode],
                         [MaximumLevels], [CoverageMode], [IsActive], [EffectiveFrom], [CreatedAtUtc])
                    VALUES ({id}, {companyId}, {overtime}, {code}, {code}, {version}, 'Sequential', 2,
                            'AllEmployees', 0, {today}, {now})
                    """);
            await db.Database.MigrateAsync();
            var history = await db.Workflows.AsNoTracking().ToDictionaryAsync(x => x.Id);
            Assert.Equal(early, history[early].WorkflowKey);
            Assert.Equal(early, history[later].WorkflowKey);
            Assert.Equal(separate, history[separate].WorkflowKey);

            ApprovalWorkflowInput Input(string code) => new("OVERTIME", code, code, ApprovalMode.Parallel, 2,
                ApprovalCoverageMode.Employees, today, null,
                [new(1, "Review", ApprovalCompletionRule.AllRequired, [employeeId], true)], [employeeId], null);

            await using var authoring = provider.CreateAsyncScope();
            var editor = authoring.ServiceProvider.GetRequiredService<ApprovalWorkflowService>();
            var choices = await editor.OptionsAsync(default);
            Assert.Equal(employeeId, Assert.Single(choices.Employees).Id);
            var legacy = await editor.GetAsync(early, default);
            Assert.Equal(2, legacy.Workflow.Version);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                editor.SetStatusAsync(early, new(true, legacy.RowVersion), default));
            await Assert.ThrowsAsync<KeyNotFoundException>(() => editor.GetAsync(later, default));
            var first = await editor.SaveAsync(null, Input("FIRST"), default);
            var second = await editor.SaveAsync(null, Input("SECOND"), default);
            var attempts = await Task.WhenAll(Activate(first), Activate(second));
            var active = Assert.Single(attempts.OfType<ApprovalWorkflowDetails>());
            var preview = await editor.PreviewAsync("OVERTIME", employeeId, choices.BusinessDate, default);
            Assert.Equal(active.Workflow.Id, preview.Workflow.Id);

            await using var revision = provider.CreateAsyncScope();
            var reviser = revision.ServiceProvider.GetRequiredService<ApprovalWorkflowService>();
            var revised = await reviser.SaveAsync(active.Workflow.Id,
                Input(active.Workflow.Code) with { Name = "Revised", RowVersion = active.RowVersion }, default);
            Assert.Equal(2, revised.Workflow.Version);
            Assert.Equal(active.Workflow.Id, revised.Workflow.Id);
            await reviser.ArchiveAsync(revised.Workflow.Id, revised.RowVersion, default);
            Assert.DoesNotContain(await editor.ListAsync(default), x => x.Id == revised.Workflow.Id);
            Assert.Equal(2, await db.Workflows.CountAsync(x => x.WorkflowKey == revised.Workflow.Id));
            Assert.True(await db.AuditEvents.AnyAsync(x => x.EventType == ApprovalEventType.WorkflowArchived));
            await Assert.ThrowsAsync<InvalidOperationException>(() => editor.PreviewAsync("OVERTIME", employeeId, choices.BusinessDate, default));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }

        async Task<ApprovalWorkflowDetails?> Activate(ApprovalWorkflowDetails draft)
        {
            await using var scope = provider.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<ApprovalWorkflowService>();
            try
            {
                return await service.SetStatusAsync(draft.Workflow.Id, new(true, draft.RowVersion), default);
            }
            catch (InvalidOperationException error) when (error.Message.Contains("overlaps"))
            {
                return null;
            }
        }
    }

    private sealed class TestCompany : ICompanyContext
    {
        public Guid? CompanyId => Company.DefaultId;
        public bool CanReadCompany(Guid companyId) => companyId == CompanyId;
        public bool CanWriteCompany(Guid companyId) => companyId == CompanyId;
    }

    private sealed class TestAccess : IApprovalAccess
    {
        public ApprovalActor RequireCompany(bool management) => new(Company.DefaultId, Guid.NewGuid(), null, Guid.NewGuid());
    }
}
