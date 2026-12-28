using Microsoft.EntityFrameworkCore;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;
using Navigation.Application.Services;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence;
using Navigation.Infrastructure.Persistence.Repositories;

namespace HrisSys.UnitTests;

public sealed class NavigationServiceTests
{
    private static readonly string[] ManagePermissions =
        ["navigation.menus.read", "navigation.menus.manage", "navigation.sections.manage",
         "navigation.preview.read", "navigation.audit.read", "identity.group.read", "identity.group.write"];

    [Fact]
    public async Task CompanyNavigationGrantsDoNotAuthorizeSharedConfigurationOrPreview()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        host.Identity.Actor = new NavigationActor(Guid.NewGuid(), "company-admin", [],
            ["navigation.menus.manage", "navigation.preview.read", "navigation.audit.read"], false);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            host.Service.PreviewAsync(new NavigationPreviewRequest([Guid.NewGuid()]), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            host.Service.AuditAsync(new NavigationAuditQuery(), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            host.Service.CreateItemAsync(ItemRequest(NavigationSeeder.WorkspaceSectionId, "test"), default));
        Assert.NotEmpty(await host.Service.CurrentTreeAsync(default));
    }

    private static NavigationTestHost CreateHost()
    {
        var host = new NavigationTestHost();
        host.Identity.Permissions.AddRange([
            new(Guid.NewGuid(), "employees.read", "read employees", "Organization", null, true),
            new(Guid.NewGuid(), "departments.read", "read departments", "Organization", null, true),
            new(Guid.NewGuid(), "positions.read", "read positions", "Organization", null, true),
            new(Guid.NewGuid(), "identity.users.read", "read users", "Identity", null, true),
            new(Guid.NewGuid(), "navigation.menus.read", "read menus", "Navigation", null, true),
            new(Guid.NewGuid(), "navigation.menus.manage", "manage menus", "Navigation", null, true),
            new(Guid.NewGuid(), "navigation.sections.manage", "manage sections", "Navigation", null, true),
            new(Guid.NewGuid(), "navigation.preview.read", "preview navigation", "Navigation", null, true),
            new(Guid.NewGuid(), "navigation.audit.read", "read navigation audit", "Navigation", null, true),
            new(Guid.NewGuid(), "disabled.permission", "disabled", "Navigation", null, false)
        ]);
        return host;
    }

    private static void UseAdmin(NavigationTestHost host, params string[] extra) =>
        host.Identity.Actor = new NavigationActor(Guid.NewGuid(), "admin", ["System Administrator"],
            ManagePermissions.Concat(extra).Distinct(StringComparer.Ordinal).ToArray(), false, "trace-1");

    private static MenuSectionRequest SectionRequest(string code, int sortOrder = 10, bool isActive = true) =>
        new(code, code, null, sortOrder, isActive);

    private static MenuItemRequest ItemRequest(Guid sectionId, string code, MenuType menuType = MenuType.InternalLink,
        string? route = "/dashboard", string? externalUrl = null, Guid? parentId = null, string icon = "LayoutDashboard",
        string[]? permissions = null, PermissionMatchMode mode = PermissionMatchMode.All, int sortOrder = 10,
        bool isActive = true, bool isVisible = true, bool isSearchable = true, bool openInNewTab = false) =>
        new(code, code, null, sectionId, parentId, icon, route, externalUrl, menuType, mode, permissions,
            sortOrder, isActive, isVisible, isSearchable, openInNewTab);

    [Fact]
    public async Task CurrentTreeRequiresHumanActorAndHidesInactiveAndHiddenItems()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Service.CurrentTreeAsync(default));

        UseAdmin(host, "employees.read", "departments.read", "positions.read", "identity.users.read");
        var workspace = (await host.Service.SectionsAsync(default)).Single(s => s.Code == "workspace");
        await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "inactive.item", isActive: false), default);
        await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "hidden.item", isVisible: false), default);
        var tree = await host.Service.CurrentTreeAsync(default);
        var workspaceItems = tree.Single(s => s.Code == "workspace").Items.Select(i => i.Code);
        Assert.Equal(new[] { "dashboard", "organization", "navigation" }, workspaceItems);
        Assert.Equal(new[] { "organization.departments", "organization.positions", "organization.employees" },
            tree.Single(s => s.Code == "workspace").Items.Single(i => i.Code == "organization").Children
                .Select(i => i.Code));
    }

    [Fact]
    public async Task TreeAppliesAllOrAnyPermissionsAndPrunesEmptyGroupsAndSections()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        UseAdmin(host);
        var sections = await host.Service.SectionsAsync(default);
        var workspace = sections.Single(s => s.Code == "workspace");
        var group = await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "reports", MenuType.Group,
            route: null, icon: "Folder"), default);
        await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "reports.any", parentId: group.Id,
            permissions: ["employees.read", "departments.read"], mode: PermissionMatchMode.Any), default);
        await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "reports.all", parentId: group.Id,
            permissions: ["employees.read", "departments.read"], mode: PermissionMatchMode.All), default);
        await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "reports.hidden", parentId: group.Id,
            isVisible: false), default);
        await host.Service.CreateSectionAsync(SectionRequest("empty"), default);

        host.Identity.Actor = new NavigationActor(Guid.NewGuid(), "reader", [], ["employees.read"], false);
        var tree = await host.Service.CurrentTreeAsync(default);
        Assert.Equal(new[] { "workspace" }, tree.Select(s => s.Code));
        var workspaceTree = tree[0];
        Assert.Equal(new[] { "dashboard", "reports", "organization" }, workspaceTree.Items.Select(i => i.Code));
        var reports = workspaceTree.Items.Single(i => i.Code == "reports");
        Assert.Equal(new[] { "reports.any" }, reports.Children.Select(i => i.Code));

        host.Identity.Actor = new NavigationActor(Guid.NewGuid(), "reader", [], ["employees.read", "departments.read"], false);
        tree = await host.Service.CurrentTreeAsync(default);
        reports = tree.Single(s => s.Code == "workspace").Items.Single(i => i.Code == "reports");
        Assert.Equal(new[] { "reports.all", "reports.any" }, reports.Children.Select(i => i.Code));
    }

    [Fact]
    public async Task ServiceRequiresPermissionsForManagementAndPreview()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        UseAdmin(host);
        var sections = await host.Service.SectionsAsync(default);
        var items = await host.Service.ItemsAsync(default);

        host.Identity.Actor = new NavigationActor(Guid.NewGuid(), "member", [], [], false);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Service.SectionsAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Service.ItemsAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            host.Service.CreateSectionAsync(SectionRequest("custom"), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            host.Service.CreateItemAsync(ItemRequest(sections[0].Id, "custom"), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Service.PreviewAsync(
            new NavigationPreviewRequest([Guid.NewGuid()]), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Service.AuditAsync(
            new NavigationAuditQuery(), default));

        host.Identity.Actor = new NavigationActor(Guid.NewGuid(), "reader", [], ["navigation.menus.read"], false);
        Assert.NotEmpty(await host.Service.SectionsAsync(default));
        Assert.NotEmpty(await host.Service.ItemsAsync(default));
        Assert.NotNull(await host.Service.OptionsAsync(default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            host.Service.CreateSectionAsync(SectionRequest("custom"), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            host.Service.UpdateItemAsync(items[0].Id, ItemRequest(sections[0].Id, items[0].Code), default));
    }

    [Fact]
    public async Task InputValidationRejectsUnsafeTargetsUnknownPermissionsAndDuplicateCodes()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        UseAdmin(host);
        var workspace = (await host.Service.SectionsAsync(default)).Single(s => s.Code == "workspace");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.CreateSectionAsync(SectionRequest("workspace"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.CreateItemAsync(ItemRequest(workspace.Id, "dashboard"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.CreateItemAsync(ItemRequest(workspace.Id, "unknown.perm",
                permissions: ["does.not.exist"]), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.CreateItemAsync(ItemRequest(workspace.Id, "inactive.perm",
                permissions: ["disabled.permission"]), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.CreateItemAsync(ItemRequest(workspace.Id, "duplicate.perm",
                permissions: ["employees.read", "employees.read"]), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.CreateItemAsync(ItemRequest(workspace.Id, "unknown.route", route: "/not-registered"), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.CreateItemAsync(ItemRequest(workspace.Id, "query.route", route: "/dashboard?x=1"), default));

        foreach (var url in new[]
                 {
                     "http://example.com", "https://localhost/path", "https://127.0.0.1/",
                     "https://user:password@example.com/", "https://example.com/has space",
                     "javascript:alert(1)"
                 })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => host.Service.CreateItemAsync(
                ItemRequest(workspace.Id, "unsafe.link", MenuType.ExternalLink, route: null, externalUrl: url),
                default));
        }

        await Assert.ThrowsAsync<ArgumentException>(() => host.Service.CreateItemAsync(
            ItemRequest(workspace.Id, "group.route", MenuType.Group, route: "/dashboard"), default));
        var link = await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "plain.link"), default);
        await Assert.ThrowsAsync<ArgumentException>(() => host.Service.CreateItemAsync(
            ItemRequest(workspace.Id, "child.link", parentId: link.Id), default));

        var otherSection = await host.Service.CreateSectionAsync(SectionRequest("other"), default);
        var otherLink = await host.Service.CreateItemAsync(ItemRequest(otherSection.Id, "other.link"), default);
        await Assert.ThrowsAsync<ArgumentException>(() => host.Service.CreateItemAsync(
            ItemRequest(workspace.Id, "cross.section", parentId: otherLink.Id), default));
    }

    [Fact]
    public async Task HierarchyRulesRejectCyclesAndMoveDescendantsWithTheirSection()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        UseAdmin(host);
        var workspace = (await host.Service.SectionsAsync(default)).Single(s => s.Code == "workspace");
        var parent = await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "parent", MenuType.Group,
            route: null, icon: "Folder"), default);
        var child = await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "child", MenuType.Group,
            route: null, icon: "Folder", parentId: parent.Id), default);
        var leaf = await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "leaf", parentId: child.Id), default);

        var cycle = ItemRequest(workspace.Id, "parent", MenuType.Group, route: null, icon: "Folder",
            parentId: leaf.Id);
        cycle = cycle with { RowVersion = parent.RowVersion };
        await Assert.ThrowsAsync<ArgumentException>(() => host.Service.UpdateItemAsync(parent.Id, cycle, default));

        var custom = await host.Service.CreateSectionAsync(SectionRequest("custom"), default);
        var moved = await host.Service.UpdateItemAsync(parent.Id, ItemRequest(custom.Id, "parent", MenuType.Group,
            route: null, icon: "Folder") with { RowVersion = parent.RowVersion }, default);
        Assert.Equal(custom.Id, moved.MenuSectionId);
        var items = await host.Service.ItemsAsync(default);
        Assert.All(items.Where(i => i.Code is "child" or "leaf"), i => Assert.Equal(custom.Id, i.MenuSectionId));

        var descendant = items.Single(i => i.Code == "leaf");
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service.UpdateItemAsync(parent.Id,
            ItemRequest(custom.Id, "parent", route: "/dashboard") with { RowVersion = parent.RowVersion }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service.DeleteItemAsync(parent.Id, default));

        var after = await host.Service.ItemsAsync(default);
        Assert.Contains(after, i => i.Code == "leaf" && i.Id == leaf.Id);
        Assert.Equal(3, after.Count(i => i.Code is "parent" or "child" or "leaf"));
        Assert.Equal(descendant.Id, leaf.Id);
    }

    [Fact]
    public async Task SystemMenusCannotBeDeletedDisabledHiddenRedirectedOrMovedIntoInactivePlacements()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        UseAdmin(host);
        var sections = await host.Service.SectionsAsync(default);
        var administration = sections.Single(s => s.Code == "administration");
        var items = await host.Service.ItemsAsync(default);
        var group = items.Single(i => i.Code == "administration");
        var navMenu = items.Single(i => i.Code == "navigation.menus");
        Assert.True(group.IsSystem);
        Assert.True(navMenu.IsSystem);

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service.DeleteItemAsync(group.Id, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service.DeleteItemAsync(navMenu.Id, default));

        MenuItemRequest Edit(MenuItemResponse source, string? code = null, string? route = null, MenuType? type = null,
            bool active = true, bool visible = true) =>
            new(code ?? source.Code, source.Label, source.Description, source.MenuSectionId, source.ParentMenuItemId,
                source.Icon, route ?? source.Route, source.ExternalUrl, type ?? source.MenuType, source.PermissionMatchMode,
                source.Permissions, source.SortOrder, active, visible, source.IsSearchable, source.OpenInNewTab,
                source.RowVersion);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Service.UpdateItemAsync(navMenu.Id, Edit(navMenu, active: false), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Service.UpdateItemAsync(navMenu.Id, Edit(navMenu, visible: false), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Service.UpdateItemAsync(navMenu.Id, Edit(navMenu, code: "navigation.renamed"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Service.UpdateItemAsync(navMenu.Id, Edit(navMenu, route: "/dashboard"), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Service.UpdateItemAsync(navMenu.Id, Edit(navMenu, type: MenuType.Group, route: null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Service.UpdateSectionAsync(administration.Id,
            SectionRequest("administration", 20, isActive: false) with { RowVersion = administration.RowVersion },
            default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Service.DeleteSectionAsync(administration.Id, default));

        var inactive = await host.Service.CreateSectionAsync(SectionRequest("inactive", 90, isActive: false), default);
        var positions = items.Select(i => new MenuItemPositionRequest(i.Id, i.MenuSectionId, i.ParentMenuItemId,
            i.SortOrder)).ToList();
        positions[positions.FindIndex(p => p.Id == navMenu.Id)] =
            positions.Single(p => p.Id == navMenu.Id) with { MenuSectionId = inactive.Id, ParentMenuItemId = null };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Service.ReorderItemsAsync(new ReorderMenuItemsRequest(positions.ToArray()), default));
        Assert.True((await host.Service.ItemsAsync(default)).Single(i => i.Id == navMenu.Id).IsActive);
    }

    [Fact]
    public async Task ReorderSectionsAndItemsPersistsOrderAndRecordsAudit()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        UseAdmin(host);
        var sections = await host.Service.SectionsAsync(default);
        var reversed = sections.Reverse().Select(s => s.Id).ToArray();
        var reordered = await host.Service.ReorderSectionsAsync(new ReorderSectionsRequest(reversed), default);
        Assert.Equal(reversed, reordered.Select(s => s.Id));
        Assert.Equal(new[] { 10, 20 }, reordered.Select(s => s.SortOrder));

        var extra = await host.Service.CreateSectionAsync(SectionRequest("extra", 5), default);
        await Assert.ThrowsAsync<ArgumentException>(() => host.Service.ReorderSectionsAsync(
            new ReorderSectionsRequest([sections[0].Id, sections[0].Id]), default));
        await Assert.ThrowsAsync<ArgumentException>(() => host.Service.ReorderSectionsAsync(
            new ReorderSectionsRequest([sections[0].Id]), default));
        var currentSections = await host.Service.SectionsAsync(default);
        Assert.Contains(currentSections, s => s.Id == extra.Id);

        var workspace = currentSections.Single(s => s.Code == "workspace");
        var adminSection = currentSections.Single(s => s.Code == "administration");
        var adminGroup = (await host.Service.ItemsAsync(default)).Single(i => i.Code == "administration");
        var custom = await host.Service.CreateItemAsync(ItemRequest(workspace.Id, "custom.group", MenuType.Group,
            route: null, icon: "Folder"), default);

        var items = await host.Service.ItemsAsync(default);
        var positions = items.Select(i => new MenuItemPositionRequest(i.Id, i.MenuSectionId, i.ParentMenuItemId,
            i.SortOrder)).ToList();
        var employees = positions.Single(p => p.Id == items.Single(i => i.Code == "organization.employees").Id);
        employees = employees with { MenuSectionId = adminSection.Id, ParentMenuItemId = adminGroup.Id, SortOrder = 70 };
        positions[positions.FindIndex(p => p.Id == employees.Id)] = employees;
        var updated = await host.Service.ReorderItemsAsync(new ReorderMenuItemsRequest(positions.ToArray()), default);
        var moved = updated.Single(i => i.Code == "organization.employees");
        Assert.Equal(adminSection.Id, moved.MenuSectionId);
        Assert.Equal(adminGroup.Id, moved.ParentMenuItemId);
        Assert.Equal(70, moved.SortOrder);

        var missing = positions.Skip(1).ToArray();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.ReorderItemsAsync(new ReorderMenuItemsRequest(missing), default));
        Assert.Equal(adminSection.Id, (await host.Service.ItemsAsync(default))
            .Single(i => i.Code == "organization.employees").MenuSectionId);

        var selfParent = positions.Select(p => p.Id == custom.Id
            ? p with { ParentMenuItemId = custom.Id }
            : p).ToArray();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.ReorderItemsAsync(new ReorderMenuItemsRequest(selfParent), default));

        var childCyclePositions = positions.ToList();
        var customParent = childCyclePositions.Single(p => p.Id == custom.Id);
        childCyclePositions[childCyclePositions.FindIndex(p => p.Id == custom.Id)] =
            customParent with { ParentMenuItemId = moved.Id };
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.ReorderItemsAsync(new ReorderMenuItemsRequest(childCyclePositions.ToArray()), default));

        var audit = await host.Service.AuditAsync(new NavigationAuditQuery(PageSize: 100), default);
        Assert.Contains(audit.Items, a => a.EntityType == "MenuSection" && a.Action == "Reordered");
        Assert.Contains(audit.Items, a => a.EntityType == "MenuItem" && a.Action == "Moved");
        Assert.Contains(audit.Items, a => a.Action == "Created" && a.EntityType == "MenuSection");
        Assert.Equal(audit.Items.Length, audit.Total);
    }

    [Fact]
    public async Task PreviewRejectsInvalidRoleSelectionsAndFiltersByRolePermissionUnion()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        UseAdmin(host);
        var adminRole = new NavigationRoleOption(Guid.NewGuid(), "Admin", null, true, true,
            ["employees.read", "navigation.menus.read", "navigation.audit.read"]);
        var hrRole = new NavigationRoleOption(Guid.NewGuid(), "HR", null, true, false,
            ["departments.read", "positions.read"]);
        var inactiveRole = new NavigationRoleOption(Guid.NewGuid(), "Retired", null, false, false, ["employees.read"]);
        host.Identity.Roles.AddRange([adminRole, hrRole, inactiveRole]);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.PreviewAsync(new NavigationPreviewRequest([]), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.PreviewAsync(new NavigationPreviewRequest([adminRole.Id, adminRole.Id]), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.PreviewAsync(new NavigationPreviewRequest([Guid.NewGuid()]), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.PreviewAsync(new NavigationPreviewRequest([inactiveRole.Id]), default));

        var preview = await host.Service.PreviewAsync(new NavigationPreviewRequest([adminRole.Id, hrRole.Id]), default);
        Assert.Equal(new[] { adminRole.Id, hrRole.Id }, preview.RoleIds);
        Assert.Equal(new[] { "Admin", "HR" }, preview.Roles);
        Assert.Equal(new[] { "departments.read", "employees.read", "navigation.audit.read", "navigation.menus.read",
            "positions.read" }, preview.Permissions);
        var workspace = preview.Sections.Single(s => s.Code == "workspace");
        Assert.Equal(new[] { "dashboard", "organization", "navigation" }, workspace.Items.Select(i => i.Code));
        Assert.Equal(new[] { "organization.departments", "organization.positions", "organization.employees" },
            workspace.Items.Single(i => i.Code == "organization").Children.Select(i => i.Code));
        Assert.Equal(new[] { "navigation.menus" },
            workspace.Items.Single(i => i.Code == "navigation").Children.Select(i => i.Code));
        Assert.DoesNotContain(preview.Sections, s => s.Code == "administration");
    }

    [Fact]
    public async Task AuditIsAppendOnlyAndStaleRowVersionsAreRejected()
    {
        await using var host = CreateHost();
        await new NavigationSeeder(host.Db).SeedAsync();
        UseAdmin(host);
        var section = await host.Service.CreateSectionAsync(SectionRequest("custom"), default);
        var updated = await host.Service.UpdateSectionAsync(section.Id, new MenuSectionRequest(section.Code,
            "Renamed", section.Description, section.SortOrder, section.IsActive, section.RowVersion), default);
        Assert.Equal("Renamed", updated.Label);

        var audit = await host.Service.AuditAsync(new NavigationAuditQuery(Page: 1, PageSize: 1, EntityType: "MenuSection"),
            default);
        Assert.Equal(2, audit.Total);
        Assert.Single(audit.Items);
        Assert.Equal("Updated", audit.Items[0].Action);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.AuditAsync(new NavigationAuditQuery(PageSize: 101), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.Service.AuditAsync(new NavigationAuditQuery(Page: 0), default));

        host.Db.ChangeTracker.Clear();
        var entry = await host.Db.NavigationAuditLogs.AsNoTracking().FirstAsync();
        host.Db.Entry(entry).State = EntityState.Modified;
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Db.SaveChangesAsync());
        host.Db.Entry(entry).State = EntityState.Deleted;
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Db.SaveChangesAsync());
        host.Db.Entry(entry).State = EntityState.Unchanged;

        var stored = await host.Db.MenuSections.SingleAsync(s => s.Id == section.Id);
        host.Db.Entry(stored).Property(nameof(MenuSection.RowVersion)).CurrentValue = new byte[] { 1, 2, 3, 4 };
        await host.Db.SaveChangesAsync(acceptAllChangesOnSuccess: true);
        host.Db.ChangeTracker.Clear();
        var current = (await host.Service.SectionsAsync(default)).Single(s => s.Id == section.Id);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, current.RowVersion);
        await Assert.ThrowsAsync<StaleNavigationRecordException>(() => host.Service.UpdateSectionAsync(section.Id,
            SectionRequest("custom", 30) with { RowVersion = [9, 9, 9, 9] }, default));
        var succeeded = await host.Service.UpdateSectionAsync(section.Id,
            SectionRequest("custom", 30) with { RowVersion = current.RowVersion }, default);
        Assert.Equal(30, succeeded.SortOrder);
    }
}

internal sealed class NavigationTestHost : IAsyncDisposable
{
    public NavigationDbContext Db { get; }
    public NavigationRepository Repository { get; }
    public FakeNavigationIdentity Identity { get; } = new();
    public NavigationService Service { get; }

    public NavigationTestHost()
    {
        var options = new DbContextOptionsBuilder<NavigationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        Db = new NavigationDbContext(options);
        Repository = new NavigationRepository(Db);
        Service = new NavigationService(Repository, Identity);
    }

    public ValueTask DisposeAsync() => Db.DisposeAsync();
}

internal sealed class FakeNavigationIdentity : INavigationIdentityDirectory
{
    public NavigationActor? Actor { get; set; }
    public List<NavigationPermissionOption> Permissions { get; } = [];
    public List<NavigationRoleOption> Roles { get; } = [];

    public Task<NavigationActor?> CurrentAsync(CancellationToken ct) => Task.FromResult(Actor);

    public Task<NavigationPermissionOption[]> PermissionsAsync(CancellationToken ct) =>
        Task.FromResult(Permissions.ToArray());

    public Task<NavigationRoleOption[]> RolesAsync(CancellationToken ct) =>
        Task.FromResult(Roles.Where(r => r.IsActive).ToArray());
}
