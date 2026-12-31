using Identity.Application.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;
using Navigation.Application.Services;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence;
using Navigation.Infrastructure.Persistence.Repositories;

namespace HrisSys.IntegrationTests;

public sealed class NavigationSqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task SqlServerEnforcesUniqueCodesRowVersionAndStaleWrites()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_NavigationTest_"
            + Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<NavigationDbContext>().UseSqlServer(connection).Options;
        try
        {
            await using var db = new NavigationDbContext(options);
            await db.Database.MigrateAsync();
            await new NavigationSeeder(db).SeedAsync();
            await new NavigationSeeder(db).SeedAsync();
            Assert.Equal(2, await db.MenuSections.CountAsync());
            Assert.Equal(104, await db.MenuItems.CountAsync());
            Assert.Contains(await db.MenuItems.ToArrayAsync(), item => item.Code == "offboarding.overview");
            Assert.Contains(await db.MenuItems.ToArrayAsync(), item => item.Id == NavigationSeeder.RecruitmentInterviewsId);
            Assert.Contains(await db.MenuItems.ToArrayAsync(), item => item.Id == NavigationSeeder.RecruitmentMyInterviewsId);
            Assert.Contains(await db.MenuItems.ToArrayAsync(), item => item.Id == NavigationSeeder.RecruitmentAssessmentsId);
            Assert.Contains(await db.MenuItems.ToArrayAsync(), item => item.Id == NavigationSeeder.RecruitmentVerificationsId);
            Assert.Contains(await db.MenuItems.ToArrayAsync(), item => item.Id == NavigationSeeder.RecruitmentSelectionsId);
            Assert.Equal(NavigationSeeder.RecruitmentGroupId,
                (await db.MenuItems.SingleAsync(item => item.Id == NavigationSeeder.RecruitmentSettingsId)).ParentMenuItemId);

            var first = MenuSection.Create("concurrent", "First", null, 90, true, null, DateTime.UtcNow);
            db.MenuSections.Add(first);
            await db.SaveChangesAsync();
            Assert.Equal(8, first.RowVersion.Length);

            await using var other = new NavigationDbContext(options);
            var stale = await other.MenuSections.SingleAsync(s => s.Id == first.Id);
            first.Update("concurrent", "Updated", null, 90, true, null, DateTime.UtcNow);
            await db.SaveChangesAsync();
            stale.Update("concurrent", "Outdated", null, 90, true, null, DateTime.UtcNow);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync());

            var duplicate = MenuItem.Create("duplicate.code", "One", null, first.Id, null, "Star", "/dashboard",
                null, MenuType.InternalLink, PermissionMatchMode.All, 10, true, true, true, false, false, null,
                DateTime.UtcNow);
            db.MenuItems.Add(duplicate);
            await db.SaveChangesAsync();
            var second = MenuItem.Create("duplicate.code", "Two", null, first.Id, null, "Star", "/dashboard",
                null, MenuType.InternalLink, PermissionMatchMode.All, 20, true, true, true, false, false, null,
                DateTime.UtcNow);
            db.MenuItems.Add(second);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(2601, Assert.IsType<SqlException>(error.InnerException).Number);

            db.ChangeTracker.Clear();
            var audit = new NavigationAuditLog
            {
                EntityType = "MenuSection", EntityId = first.Id, Action = "Created", PerformedAtUtc = DateTime.UtcNow
            };
            db.NavigationAuditLogs.Add(audit);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var storedAudit = await db.NavigationAuditLogs.AsNoTracking().SingleAsync(a => a.Id == audit.Id);
            db.Entry(storedAudit).State = EntityState.Modified;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        finally
        {
            await using var cleanup = new NavigationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task SqlServerServiceWritesAuditAndRejectsStaleRowVersionsAtomically()
    {
        var connection = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_NavigationServiceTest_"
            + Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<NavigationDbContext>().UseSqlServer(connection).Options;
        try
        {
            await using var db = new NavigationDbContext(options);
            await db.Database.MigrateAsync();
            await new NavigationSeeder(db).SeedAsync();
            var identity = new SqlNavigationIdentity();
            var service = new NavigationService(new NavigationRepository(db), identity);
            var created = await service.CreateSectionAsync(new MenuSectionRequest("sqlcustom", "SQL custom", null, 50,
                true), default);
            var updated = await service.UpdateSectionAsync(created.Id, new MenuSectionRequest("sqlcustom", "Renamed",
                null, 60, true, created.RowVersion), default);
            Assert.Equal("Renamed", updated.Label);
            await Assert.ThrowsAsync<StaleNavigationRecordException>(() => service.UpdateSectionAsync(created.Id,
                new MenuSectionRequest("sqlcustom", "Stale", null, 70, true, created.RowVersion), default));
            var stored = await db.MenuSections.AsNoTracking().SingleAsync(s => s.Id == created.Id);
            Assert.Equal("Renamed", stored.Label);
            var audit = await service.AuditAsync(new NavigationAuditQuery(EntityType: "MenuSection", PageSize: 10), default);
            Assert.Equal(2, audit.Total);
            Assert.Equal(new[] { "Updated", "Created" }, audit.Items.Select(a => a.Action));
        }
        finally
        {
            await using var cleanup = new NavigationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}

internal sealed class SqlNavigationIdentity : INavigationIdentityDirectory
{
    private static readonly NavigationActor Actor = new(Guid.NewGuid(), "sql-admin", ["System Administrator"],
        ["navigation.menus.read", "navigation.menus.manage", "navigation.sections.manage",
         "navigation.preview.read", "navigation.audit.read", "identity.group.read", "identity.group.write"], false, "sql-trace");

    public Task<NavigationActor?> CurrentAsync(CancellationToken ct) => Task.FromResult<NavigationActor?>(Actor);

    public Task<NavigationPermissionOption[]> PermissionsAsync(CancellationToken ct) =>
        Task.FromResult(Array.Empty<NavigationPermissionOption>());

    public Task<NavigationRoleOption[]> RolesAsync(CancellationToken ct) =>
        Task.FromResult(Array.Empty<NavigationRoleOption>());
}
