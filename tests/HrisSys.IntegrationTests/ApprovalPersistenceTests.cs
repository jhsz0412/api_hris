using Approvals.Domain;
using Approvals.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class ApprovalPersistenceTests
{
    [Fact]
    public void ApprovalMigrationOnlyCreatesOwnedTablesAndUsesOrganizationKeys()
    {
        using var db = new ApprovalsDbContext(new DbContextOptionsBuilder<ApprovalsDbContext>().UseSqlServer().Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        Assert.DoesNotContain("CREATE TABLE [Organization]", sql);
        Assert.Contains("REFERENCES [Organization].[Employees] ([CompanyId], [Id])", sql);
        Assert.Contains("REFERENCES [Organization].[Departments] ([CompanyId], [Id])", sql);
        Assert.Contains("CREATE UNIQUE INDEX [IX_Requests_CompanyId_SubmissionKey]", sql);
        Assert.Contains("CHECK (", sql);
        Assert.Contains("[CK_WorkflowCoverage_Shape]", sql);
        Assert.Contains("[RowVersion] rowversion", sql);
    }

    [Fact]
    public async Task AuditAndRegistryWritesAreGuarded()
    {
        await using var db = new ApprovalsDbContext(new DbContextOptionsBuilder<ApprovalsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var audit = new ApprovalAuditEvent(Guid.NewGuid(), ApprovalEventType.WorkflowCreated, Guid.NewGuid(), DateTime.UtcNow,
            workflowId: Guid.NewGuid());
        db.AuditEvents.Add(audit);
        await db.SaveChangesAsync();
        db.Entry(audit).State = EntityState.Modified;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.Entry(audit).State = EntityState.Deleted;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

        db.ChangeTracker.Clear();
        db.ApplicationTypes.Add(ApprovalApplicationType.Registered[0]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task SqlServerEnforcesCoverageCompanyKeysSubmissionUniquenessAndAggregateConcurrency()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_ApprovalsTest_"
            + Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<ApprovalsDbContext>().UseSqlServer(connection).Options;
        var now = DateTime.UtcNow;
        var employeeId = OrganizationSeeder.DefaultEmployeeId;
        var companyId = Company.DefaultId;
        var otherCompany = new Company { Code = "OTHER", LegalName = "Other Company", DisplayName = "Other Company" };
        await using var db = new ApprovalsDbContext(options);
        try
        {
            await using (var organization = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
                .UseSqlServer(connection).Options))
            {
                await organization.Database.MigrateAsync();
                await new OrganizationSeeder(organization).SeedAsync();
                organization.Companies.Add(otherCompany);
                await organization.SaveChangesAsync();
            }
            await db.Database.MigrateAsync();
            var types = await db.ApplicationTypes.ToListAsync();
            Assert.Equal(ApprovalApplicationType.Registered.OrderBy(item => item.Id)
                    .Select(item => (item.Id, item.Code, item.Name, item.OwningModule)),
                types.OrderBy(item => item.Id).Select(item => (item.Id, item.Code, item.Name, item.OwningModule)));
            Assert.All(types, type =>
            {
                Assert.True(type.IsEnabled);
                Assert.False(type.IsConsumerAvailable);
            });
            var type = types.Single(x => x.Code == "OVERTIME");
            ApprovalWorkflow Workflow(Guid owner, string code, ApprovalCoverageMode coverage, Guid[] ids) =>
                ApprovalWorkflow.Create(owner, type, code, "Test workflow", 1, ApprovalMode.Parallel, 2, coverage,
                    true, DateOnly.FromDateTime(now), null,
                    [new(1, "First", ApprovalCompletionRule.AnyOne, [employeeId], true),
                     new(2, "Second", ApprovalCompletionRule.AnyOne, [employeeId], true)], ids, now);

            db.Workflows.Add(Workflow(otherCompany.Id, "WrongCompany", ApprovalCoverageMode.AllEmployees, []));
            var wrongCompany = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(547, Assert.IsType<SqlException>(wrongCompany.InnerException).Number);
            db.ChangeTracker.Clear();

            var workflow = Workflow(companyId, "Valid", ApprovalCoverageMode.Employees, [employeeId]);
            db.Workflows.Add(workflow);
            await db.SaveChangesAsync();
            Assert.Equal(8, workflow.RowVersion.Length);
            var coverageId = Assert.Single(workflow.Coverage).Id;
            var departmentId = OrganizationSeeder.AdminDepartmentId;
            var wrongShape = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [Approvals].[WorkflowCoverage] SET [DepartmentId] = {departmentId} WHERE [Id] = {coverageId}"));
            Assert.Equal(547, wrongShape.Number);

            var employment = new ApprovalEmployment(companyId, employeeId, Guid.NewGuid(), departmentId, true);
            var source = Guid.NewGuid();
            var key = Guid.NewGuid();
            ApprovalRequest Submit() => ApprovalRequest.SnapshotSubmission(type, [workflow], source, key, employment,
                new Dictionary<Guid, ApprovalEmployment> { [employeeId] = employment }, now, TimeZoneInfo.Utc);
            var request = Submit();
            db.Requests.Add(request);
            await db.SaveChangesAsync();
            db.Requests.Add(Submit());
            var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(2601, Assert.IsType<SqlException>(duplicate.InnerException).Number);
            db.ChangeTracker.Clear();

            await using var secondWriter = new ApprovalsDbContext(options);
            var first = await db.Requests.Include(x => x.Levels).ThenInclude(x => x.Tasks).SingleAsync();
            var stale = await secondWriter.Requests.Include(x => x.Levels).ThenInclude(x => x.Tasks).SingleAsync();
            Assert.Equal(DateTimeKind.Utc, first.SubmittedAtUtc.Kind);
            var firstTask = first.Levels.Single(x => x.LevelNumber == 1).Tasks.Single();
            var secondTask = stale.Levels.Single(x => x.LevelNumber == 2).Tasks.Single();
            first.RecordDecision(firstTask.Id, employeeId, ApprovalDecision.Approve, now);
            await db.SaveChangesAsync();
            stale.RecordDecision(secondTask.Id, employeeId, ApprovalDecision.Reject, now, "Requires correction.");
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondWriter.SaveChangesAsync());
            db.ChangeTracker.Clear();
            var saved = await db.Requests.Include(x => x.Levels).ThenInclude(x => x.Tasks).SingleAsync();
            Assert.Equal(ApprovalRequestStatus.Pending, saved.Status);
            Assert.Equal(1, saved.DecisionCount);
            Assert.Equal(ApprovalTaskStatus.Pending, saved.Levels.Single(x => x.LevelNumber == 2).Tasks.Single().Status);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
