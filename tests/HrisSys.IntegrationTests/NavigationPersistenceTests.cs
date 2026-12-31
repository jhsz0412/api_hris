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
        Assert.Equal(104, itemCount);
        Assert.Contains(await db.MenuItems.ToArrayAsync(), item => item.Code == "offboarding.overview");
        var workspaceTopLevel = await db.MenuItems
            .Where(i => i.MenuSectionId == NavigationSeeder.WorkspaceSectionId && i.ParentMenuItemId == null)
            .OrderBy(i => i.SortOrder).ThenBy(i => i.Label).Select(i => i.Code).ToArrayAsync();
        Assert.Equal(new[] { "dashboard", "organization", "personnel", "employee-relations", "recruitment", "onboarding", "offboarding", "performance", "approvals", "benefits", "overtime", "leave", "scheduling", "employee-self-service", "navigation", "timekeeping" },
            workspaceTopLevel);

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
    public async Task NavigationSeederMigratesUntouchedLegacyItemsAndKeepsCustomEdits()
    {
        await using var db = new NavigationDbContext(new DbContextOptionsBuilder<NavigationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var seeder = new NavigationSeeder(db);
        await seeder.SeedAsync();
        var now = DateTime.UtcNow;

        var employees = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.EmployeesId);
        employees.Move(NavigationSeeder.WorkspaceSectionId, null, 20, null, now);

        var inbox = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.ApprovalInboxId);
        inbox.Update(inbox.Code, "My Approval Inbox", inbox.Description, inbox.MenuSectionId,
            inbox.ParentMenuItemId, inbox.Icon, inbox.Route, inbox.ExternalUrl, inbox.MenuType,
            inbox.PermissionMatchMode, inbox.SortOrder, inbox.IsActive, inbox.IsVisible, inbox.IsSearchable,
            inbox.OpenInNewTab, null, now);
        inbox.Move(NavigationSeeder.WorkspaceSectionId, null, 70, null, now);

        var calendar = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.LeaveCalendarId);
        calendar.Update(calendar.Code, calendar.Label, calendar.Description, calendar.MenuSectionId,
            calendar.ParentMenuItemId, calendar.Icon, "/leave/calendar", calendar.ExternalUrl, calendar.MenuType,
            calendar.PermissionMatchMode, calendar.SortOrder, calendar.IsActive, calendar.IsVisible,
            calendar.IsSearchable, calendar.OpenInNewTab, null, now);
        calendar.Move(NavigationSeeder.AdministrationSectionId, NavigationSeeder.AdministrationMenuId, 90,
            null, now);

        var departments = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.DepartmentsId);
        departments.Move(NavigationSeeder.AdministrationSectionId, NavigationSeeder.AdministrationMenuId, 99,
            null, now);

        var myLeave = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.MyLeaveId);
        myLeave.Update(myLeave.Code, "Vacation", myLeave.Description, myLeave.MenuSectionId,
            myLeave.ParentMenuItemId, myLeave.Icon, myLeave.Route, myLeave.ExternalUrl, myLeave.MenuType,
            myLeave.PermissionMatchMode, myLeave.SortOrder, myLeave.IsActive, myLeave.IsVisible,
            myLeave.IsSearchable, myLeave.OpenInNewTab, null, now);
        myLeave.Move(NavigationSeeder.WorkspaceSectionId, null, 90, null, now);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await seeder.SeedAsync();

        employees = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.EmployeesId);
        Assert.Equal(NavigationSeeder.WorkspaceSectionId, employees.MenuSectionId);
        Assert.Equal(NavigationSeeder.OrganizationGroupId, employees.ParentMenuItemId);
        Assert.Equal(30, employees.SortOrder);

        inbox = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.ApprovalInboxId);
        Assert.Equal("Approval Inbox", inbox.Label);
        Assert.Equal(NavigationSeeder.WorkspaceSectionId, inbox.MenuSectionId);
        Assert.Equal(NavigationSeeder.ApprovalManagementGroupId, inbox.ParentMenuItemId);
        Assert.Equal(10, inbox.SortOrder);

        calendar = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.LeaveCalendarId);
        Assert.Equal("/scheduling/calendar", calendar.Route);
        Assert.Equal(NavigationSeeder.WorkspaceSectionId, calendar.MenuSectionId);
        Assert.Equal(NavigationSeeder.WorkshiftSchedulesGroupId, calendar.ParentMenuItemId);
        Assert.Equal(10, calendar.SortOrder);

        departments = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.DepartmentsId);
        Assert.Equal(NavigationSeeder.AdministrationSectionId, departments.MenuSectionId);
        Assert.Equal(NavigationSeeder.AdministrationMenuId, departments.ParentMenuItemId);
        Assert.Equal(99, departments.SortOrder);

        myLeave = await db.MenuItems.SingleAsync(i => i.Id == NavigationSeeder.MyLeaveId);
        Assert.Equal("Vacation", myLeave.Label);
        Assert.Equal(NavigationSeeder.WorkspaceSectionId, myLeave.MenuSectionId);
        Assert.Equal(NavigationSeeder.LeaveManagementGroupId, myLeave.ParentMenuItemId);
        Assert.Equal(50, myLeave.SortOrder);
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
