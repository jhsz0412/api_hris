using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Navigation.Application.Services;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class NavigationPersistenceTests
{
    [Fact]
    public async Task IdentityRegistryRegistersNavigationPermissionsAndAccessDirectoryFiltersRoles()
    {
        await using var db = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await new IdentitySeeder(db, new PasswordService()).SeedAsync(Guid.NewGuid().ToString());

        var navigationCodes = new[]
        {
            "navigation.menus.read", "navigation.menus.manage", "navigation.sections.manage",
            "navigation.preview.read", "navigation.audit.read"
        };
        var permissions = await db.Permissions.ToListAsync();
        Assert.All(navigationCodes, code => Assert.Contains(permissions, p => p.Code == code && p.IsActive &&
            p.Module == "Navigation"));
        var admin = await db.Roles.Include(r => r.Permissions).SingleAsync(r => r.Id == AdministrationService.AdministratorRoleId);
        Assert.All(navigationCodes, code => Assert.Contains(admin.Permissions, p => p.Code == code));

        var inactiveRole = new Role { Name = "Retired", IsActive = false };
        inactiveRole.ReplacePermissions([permissions.Single(p => p.Code == "employees.read")]);
        var readerRole = new Role { Name = "Reader" };
        readerRole.ReplacePermissions([permissions.Single(p => p.Code == "employees.read")]);
        db.Roles.AddRange(inactiveRole, readerRole);
        await db.SaveChangesAsync();
        var positions = await db.Permissions.SingleAsync(p => p.Code == "positions.read");
        positions.IsActive = false;
        await db.SaveChangesAsync();

        var current = new CurrentAccess { CompanyId = CompanySecurity.DefaultCompanyId };
        var directory = new IdentityAccessDirectory(db, current);
        Assert.Null(await directory.CurrentAsync(default));

        current.SessionId = Guid.NewGuid();
        current.Id = Guid.NewGuid();
        current.Username = "reader";
        current.Roles = ["Reader", "Reader"];
        current.Grants = [new("employees.read", ScopeType.Organization, null), new("positions.read", ScopeType.Organization, null),
            new("employees.read", ScopeType.Department, Guid.NewGuid())];
        current.MustChangePassword = true;
        var actor = await directory.CurrentAsync(default);
        Assert.NotNull(actor);
        Assert.Equal("reader", actor!.Username);
        Assert.Equal(new[] { "Reader" }, actor.Roles);
        Assert.Equal(new[] { "employees.read", "positions.read" }, actor.Permissions);
        Assert.True(actor.MustChangePassword);

        var roles = await directory.RolesAsync(default);
        Assert.DoesNotContain(roles, r => r.Id == inactiveRole.Id);
        var reader = roles.Single(r => r.Id == readerRole.Id);
        Assert.Equal(new[] { "employees.read" }, reader.PermissionCodes);

        Assert.DoesNotContain(await directory.PermissionsAsync(false, default), p => p.Code == "positions.read");
        Assert.Contains(await directory.PermissionsAsync(true, default), p => p.Code == "positions.read" && !p.IsActive);
    }

    [Fact]
    public async Task NavigationSeederIsIdempotentAndPreservesSeededAndCustomRecords()
    {
        await using var db = new NavigationDbContext(new DbContextOptionsBuilder<NavigationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var seeder = new NavigationSeeder(db);
        await seeder.SeedAsync();
        var sectionCount = await db.MenuSections.CountAsync();
        var itemCount = await db.MenuItems.CountAsync();
        Assert.Equal(2, sectionCount);
        Assert.Equal(17, itemCount);

        var dashboard = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.DashboardId);
        dashboard.Update(dashboard.Code, "Home", "Custom dashboard label", dashboard.MenuSectionId, null,
            dashboard.Icon, dashboard.Route, null, MenuType.InternalLink, dashboard.PermissionMatchMode,
            dashboard.SortOrder, true, true, true, false, Guid.NewGuid(), DateTime.UtcNow);
        var customSection = MenuSection.Create("custom", "Custom", null, 99, true, null, DateTime.UtcNow);
        db.MenuSections.Add(customSection);
        var customItem = MenuItem.Create("custom.item", "Custom item", null, customSection.Id, null, "Star",
            "/dashboard", null, MenuType.InternalLink, PermissionMatchMode.All, 10, true, true, true, false,
            false, null, DateTime.UtcNow);
        customItem.SetPermissions(["employees.read"]);
        db.MenuItems.Add(customItem);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await seeder.SeedAsync();
        Assert.Equal(sectionCount + 1, await db.MenuSections.CountAsync());
        Assert.Equal(itemCount + 1, await db.MenuItems.CountAsync());
        var preserved = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.DashboardId);
        Assert.Equal("Home", preserved.Label);
        Assert.Equal("Custom dashboard label", preserved.Description);
        Assert.Equal("Custom", (await db.MenuSections.SingleAsync(s => s.Id == customSection.Id)).Label);
        Assert.Equal(customItem.Id, (await db.MenuItems.SingleAsync(i => i.Code == "custom.item")).Id);

        var seededItems = await db.MenuItems.Include(i => i.Permissions).Where(i => i.Id != customItem.Id).ToListAsync();
        Assert.All(seededItems.Where(i => i.MenuType == MenuType.InternalLink),
            i => Assert.True(NavigationRouteCatalog.IsRegistered(i.Route!)));
        Assert.Contains(seededItems, i => i.Id == NavigationSeeder.NavigationMenusId && i.IsSystem &&
            i.Permissions.Select(p => p.PermissionCode).SequenceEqual(["navigation.menus.read"]));
    }

    [Fact]
    public void NavigationSqlServerMigrationMatchesModelAndProducesIdempotentSql()
    {
        using var db = new NavigationDbContext(new DbContextOptionsBuilder<NavigationDbContext>()
            .UseSqlServer("Server=localhost;Database=HrisSysScriptOnly;Integrated Security=True").Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        foreach (var table in new[] { "MenuSections", "MenuItems", "MenuItemPermissions", "NavigationAuditLogs" })
            Assert.Contains($"CREATE TABLE [Navigation].[{table}]", sql);
        Assert.Contains("CK_MenuItems_Target", sql);
        Assert.Contains("CK_MenuItems_ParentSelf", sql);
        Assert.Contains("CK_MenuSections_SortOrder", sql);
        Assert.Contains("IX_MenuItems_Code", sql);
        Assert.Contains("IX_MenuSections_Code", sql);
        Assert.Contains("IF NOT EXISTS", sql);
    }
}
