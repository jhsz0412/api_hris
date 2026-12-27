using System.Text.Json;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;
using Navigation.Domain.Entities;

namespace Navigation.Application.Services;

public sealed class NavigationService(INavigationRepository repository, INavigationIdentityDirectory identity)
{
    private const string SectionEntity = "MenuSection";
    private const string ItemEntity = "MenuItem";
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task<NavigationTreeResponse[]> CurrentTreeAsync(CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        var sections = await repository.SectionsAsync(ct);
        var items = await repository.ItemsAsync(ct);
        return BuildTree(sections, items, new HashSet<string>(actor.Permissions, StringComparer.Ordinal));
    }

    public async Task<MenuSectionResponse[]> SectionsAsync(CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.menus.read");
        var sections = await repository.SectionsAsync(ct);
        var items = await repository.ItemsAsync(ct);
        return sections.OrderBy(s => s.SortOrder).ThenBy(s => s.Label, StringComparer.OrdinalIgnoreCase)
            .Select(s => MapSection(s, items.Count(i => i.MenuSectionId == s.Id))).ToArray();
    }

    public async Task<MenuItemResponse[]> ItemsAsync(CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.menus.read");
        var items = await repository.ItemsAsync(ct);
        return items.OrderBy(i => i.SortOrder).ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
            .Select(MapItem).ToArray();
    }

    public async Task<NavigationOptionsResponse> OptionsAsync(CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.menus.read");
        var permissions = await identity.PermissionsAsync(ct);
        var roles = await identity.RolesAsync(ct);
        return new(permissions.OrderBy(p => p.Code, StringComparer.Ordinal).ToArray(),
            roles.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
            NavigationRouteCatalog.Routes);
    }

    public async Task<NavigationPreviewResponse> PreviewAsync(NavigationPreviewRequest request, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.preview.read");
        if (request.RoleIds is null || request.RoleIds.Length == 0)
            throw new ArgumentException("Select at least one role to preview.");
        if (request.RoleIds.Distinct().Count() != request.RoleIds.Length)
            throw new ArgumentException("Select each role at most once.");
        var available = await identity.RolesAsync(ct);
        var selected = new List<NavigationRoleOption>();
        foreach (var id in request.RoleIds)
        {
            var role = available.SingleOrDefault(r => r.Id == id)
                ?? throw new ArgumentException("Unknown or inactive role.");
            selected.Add(role);
        }
        var permissions = selected.SelectMany(r => r.PermissionCodes).ToHashSet(StringComparer.Ordinal);
        var sections = await repository.SectionsAsync(ct);
        var items = await repository.ItemsAsync(ct);
        return new(request.RoleIds, selected.Select(r => r.Name).ToArray(),
            permissions.OrderBy(p => p, StringComparer.Ordinal).ToArray(),
            BuildTree(sections, items, permissions));
    }

    public async Task<NavigationPageResult<NavigationAuditLogResponse>> AuditAsync(NavigationAuditQuery query, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.audit.read");
        if (query.Page is < 1 or > 1000000 || query.PageSize is < 1 or > 100)
            throw new ArgumentException("Use a positive page and a page size of 1 to 100.");
        var (items, total) = await repository.AuditAsync(query, ct);
        return new(items.Select(a => new NavigationAuditLogResponse(a.Id, a.EntityType, a.EntityId, a.Action,
            a.OldValues, a.NewValues, a.PerformedByUserId, a.PerformedAtUtc, a.CorrelationId)).ToArray(), total);
    }

    public async Task<MenuSectionResponse> CreateSectionAsync(MenuSectionRequest request, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.sections.manage");
        var now = DateTime.UtcNow;
        var code = NavigationRules.NormalizeCode(request.Code, "Section code");
        var section = await repository.WriteAsync(async () =>
        {
            var sections = await repository.SectionsForUpdateAsync(ct);
            if (sections.Any(s => s.Code == code))
                throw new ArgumentException("A menu section with this code already exists.");
            var created = MenuSection.Create(code, request.Label, request.Description, request.SortOrder,
                request.IsActive, actor.UserId, now);
            repository.AddSection(created);
            repository.AddAudit(AuditEntry(SectionEntity, created.Id, "Created", null, SectionSnapshot(created),
                actor, now));
            return created;
        }, ct);
        return MapSection(section, 0);
    }

    public async Task<MenuSectionResponse> UpdateSectionAsync(Guid id, MenuSectionRequest request, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.sections.manage");
        var now = DateTime.UtcNow;
        var code = NavigationRules.NormalizeCode(request.Code, "Section code");
        var section = await repository.WriteAsync(async () =>
        {
            var sections = await repository.SectionsForUpdateAsync(ct);
            var existing = sections.SingleOrDefault(s => s.Id == id) ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            if (sections.Any(s => s.Id != id && s.Code == code))
                throw new ArgumentException("A menu section with this code already exists.");
            if (existing.IsActive && !request.IsActive)
            {
                var items = await repository.ItemsForUpdateAsync(ct);
                if (items.Any(i => i.MenuSectionId == id && i.IsSystem))
                    throw new InvalidOperationException("Sections containing system menus cannot be deactivated.");
            }
            var oldValues = SectionSnapshot(existing);
            existing.Update(code, request.Label, request.Description, request.SortOrder, request.IsActive,
                actor.UserId, now);
            repository.AddAudit(AuditEntry(SectionEntity, existing.Id, "Updated", oldValues, SectionSnapshot(existing),
                actor, now));
            return existing;
        }, ct);
        var itemCount = (await repository.ItemsAsync(ct)).Count(i => i.MenuSectionId == id);
        return MapSection(section, itemCount);
    }

    public async Task DeleteSectionAsync(Guid id, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.sections.manage");
        var now = DateTime.UtcNow;
        await repository.WriteAsync(async () =>
        {
            var sections = await repository.SectionsForUpdateAsync(ct);
            var section = sections.SingleOrDefault(s => s.Id == id) ?? throw new KeyNotFoundException();
            var items = await repository.ItemsForUpdateAsync(ct);
            if (items.Any(i => i.MenuSectionId == id))
                throw new InvalidOperationException("Move or delete menu items before deleting this section.");
            var oldValues = SectionSnapshot(section);
            repository.RemoveSection(section);
            repository.AddAudit(AuditEntry(SectionEntity, section.Id, "Deleted", oldValues, null, actor, now));
            return true;
        }, ct);
    }

    public async Task<MenuSectionResponse[]> ReorderSectionsAsync(ReorderSectionsRequest request, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.sections.manage");
        if (request.SectionIds is null) throw new ArgumentException("Provide the ordered section identifiers.");
        if (request.SectionIds.Distinct().Count() != request.SectionIds.Length)
            throw new ArgumentException("Include each menu section at most once.");
        var now = DateTime.UtcNow;
        var sections = await repository.WriteAsync(async () =>
        {
            var all = await repository.SectionsForUpdateAsync(ct);
            if (request.SectionIds.Length != all.Count || all.Any(s => !request.SectionIds.Contains(s.Id)))
                throw new ArgumentException("Include every menu section exactly once.");
            var byId = all.ToDictionary(s => s.Id);
            for (var index = 0; index < request.SectionIds.Length; index++)
            {
                var section = byId[request.SectionIds[index]];
                var sortOrder = (index + 1) * 10;
                if (section.SortOrder == sortOrder) continue;
                var oldValues = SectionSnapshot(section);
                section.Reorder(sortOrder, actor.UserId, now);
                repository.AddAudit(AuditEntry(SectionEntity, section.Id, "Reordered", oldValues,
                    SectionSnapshot(section), actor, now));
            }
            return all;
        }, ct);
        var items = await repository.ItemsAsync(ct);
        return sections.OrderBy(s => s.SortOrder).ThenBy(s => s.Label, StringComparer.OrdinalIgnoreCase)
            .Select(s => MapSection(s, items.Count(i => i.MenuSectionId == s.Id))).ToArray();
    }

    public async Task<MenuItemResponse> CreateItemAsync(MenuItemRequest request, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.menus.manage");
        var permissions = await ValidatePermissionCodesAsync(request.Permissions, ct);
        ValidateRequestedRoute(request.MenuType, request.Route);
        var now = DateTime.UtcNow;
        var item = await repository.WriteAsync(async () =>
        {
            var sections = await repository.SectionsForUpdateAsync(ct);
            if (sections.All(s => s.Id != request.MenuSectionId))
                throw new ArgumentException("Menu section does not exist.");
            var items = await repository.ItemsForUpdateAsync(ct);
            var code = NavigationRules.NormalizeCode(request.Code);
            if (items.Any(i => i.Code == code))
                throw new ArgumentException("A menu item with this code already exists.");
            ValidateParent(request.MenuSectionId, request.ParentMenuItemId, null, items);
            var created = MenuItem.Create(request.Code, request.Label, request.Description, request.MenuSectionId,
                request.ParentMenuItemId, request.Icon, request.Route, request.ExternalUrl, request.MenuType,
                request.PermissionMatchMode, request.SortOrder, request.IsActive, request.IsVisible,
                request.IsSearchable, request.OpenInNewTab, false, actor.UserId, now);
            created.SetPermissions(permissions);
            repository.AddItem(created);
            repository.AddAudit(AuditEntry(ItemEntity, created.Id, "Created", null, ItemSnapshot(created), actor, now));
            return created;
        }, ct);
        return MapItem(item);
    }

    public async Task<MenuItemResponse> UpdateItemAsync(Guid id, MenuItemRequest request, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.menus.manage");
        var permissions = await ValidatePermissionCodesAsync(request.Permissions, ct);
        ValidateRequestedRoute(request.MenuType, request.Route);
        var now = DateTime.UtcNow;
        var item = await repository.WriteAsync(async () =>
        {
            var sections = await repository.SectionsForUpdateAsync(ct);
            var items = await repository.ItemsForUpdateAsync(ct);
            var existing = items.SingleOrDefault(i => i.Id == id) ?? throw new KeyNotFoundException();
            CheckVersion(existing.RowVersion, request.RowVersion);
            var code = NavigationRules.NormalizeCode(request.Code);
            if (items.Any(i => i.Id != id && i.Code == code))
                throw new ArgumentException("A menu item with this code already exists.");
            var section = sections.SingleOrDefault(s => s.Id == request.MenuSectionId)
                ?? throw new ArgumentException("Menu section does not exist.");
            var descendants = DescendantsOf(existing.Id, items);
            var subtree = new List<MenuItem> { existing };
            subtree.AddRange(descendants);
            var subtreeHasSystem = subtree.Any(i => i.IsSystem);

            if (existing.IsSystem)
            {
                if (request.MenuType != existing.MenuType)
                    throw new InvalidOperationException("System menus cannot change menu type.");
                if (code != existing.Code)
                    throw new InvalidOperationException("System menu codes cannot be changed.");
                if (!request.IsActive || !request.IsVisible)
                    throw new InvalidOperationException("System menus cannot be deactivated or hidden.");
                if (existing.MenuType == MenuType.InternalLink &&
                    NavigationRules.NormalizeRoute(request.Route) != existing.Route)
                    throw new InvalidOperationException("System menu routes cannot be changed.");
            }
            if (existing.MenuType == MenuType.Group && request.MenuType != MenuType.Group && descendants.Count > 0)
                throw new InvalidOperationException("Move or remove child menu items before changing the menu type.");
            if (subtreeHasSystem && (!request.IsActive || !request.IsVisible))
                throw new InvalidOperationException("Menus containing system items cannot be deactivated or hidden.");
            ValidateParent(request.MenuSectionId, request.ParentMenuItemId, existing.Id, items);
            if (subtreeHasSystem)
            {
                if (!section.IsActive)
                    throw new InvalidOperationException("System menus must remain in an active section.");
                EnsureParentChainAccessible(request.MenuSectionId, request.ParentMenuItemId, items);
            }

            var oldValues = ItemSnapshot(existing);
            var oldSectionId = existing.MenuSectionId;
            existing.Update(request.Code, request.Label, request.Description, request.MenuSectionId,
                request.ParentMenuItemId, request.Icon, request.Route, request.ExternalUrl, request.MenuType,
                request.PermissionMatchMode, request.SortOrder, request.IsActive, request.IsVisible,
                request.IsSearchable, request.OpenInNewTab, actor.UserId, now);
            existing.SetPermissions(permissions);
            repository.AddAudit(AuditEntry(ItemEntity, existing.Id, "Updated", oldValues, ItemSnapshot(existing),
                actor, now));

            if (oldSectionId != existing.MenuSectionId)
            {
                foreach (var descendant in descendants.Where(d => d.MenuSectionId != existing.MenuSectionId))
                {
                    var descendantOld = ItemSnapshot(descendant);
                    descendant.MoveToSection(existing.MenuSectionId, actor.UserId, now);
                    repository.AddAudit(AuditEntry(ItemEntity, descendant.Id, "Moved", descendantOld,
                        ItemSnapshot(descendant), actor, now));
                }
            }
            return existing;
        }, ct);
        return MapItem(item);
    }

    public async Task DeleteItemAsync(Guid id, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.menus.manage");
        var now = DateTime.UtcNow;
        await repository.WriteAsync(async () =>
        {
            var items = await repository.ItemsForUpdateAsync(ct);
            var item = items.SingleOrDefault(i => i.Id == id) ?? throw new KeyNotFoundException();
            if (item.IsSystem) throw new InvalidOperationException("System menus cannot be deleted.");
            if (items.Any(i => i.ParentMenuItemId == id))
                throw new InvalidOperationException("Move or remove child menu items before deleting.");
            var oldValues = ItemSnapshot(item);
            repository.RemoveItem(item);
            repository.AddAudit(AuditEntry(ItemEntity, item.Id, "Deleted", oldValues, null, actor, now));
            return true;
        }, ct);
    }

    public async Task<MenuItemResponse[]> ReorderItemsAsync(ReorderMenuItemsRequest request, CancellationToken ct)
    {
        var actor = await RequireActorAsync(ct);
        Require(actor, "navigation.menus.manage");
        if (request.Items is null) throw new ArgumentException("Provide the menu item positions.");
        if (request.Items.Select(i => i.Id).Distinct().Count() != request.Items.Length)
            throw new ArgumentException("Include each menu item at most once.");
        var now = DateTime.UtcNow;
        var items = await repository.WriteAsync(async () =>
        {
            var sections = await repository.SectionsForUpdateAsync(ct);
            var all = await repository.ItemsForUpdateAsync(ct);
            if (request.Items.Length != all.Count || all.Any(i => request.Items.All(p => p.Id != i.Id)))
                throw new ArgumentException("Include every menu item exactly once.");
            var positions = request.Items.ToDictionary(p => p.Id);
            var byId = all.ToDictionary(i => i.Id);
            var sectionsById = sections.ToDictionary(s => s.Id);
            foreach (var position in request.Items)
            {
                if (position.SortOrder < 0) throw new ArgumentException("Sort order cannot be negative.");
                if (!sectionsById.ContainsKey(position.MenuSectionId))
                    throw new ArgumentException("Menu section does not exist.");
                if (position.ParentMenuItemId == position.Id)
                    throw new ArgumentException("A menu item cannot be its own parent.");
                if (position.ParentMenuItemId is Guid parentId)
                {
                    if (!positions.TryGetValue(parentId, out var parentPosition))
                        throw new ArgumentException("Parent menu item does not exist.");
                    if (byId[parentId].MenuType != MenuType.Group)
                        throw new ArgumentException("Only group menu items can have children.");
                    if (parentPosition.MenuSectionId != position.MenuSectionId)
                        throw new ArgumentException("Parent menu item must belong to the same section.");
                }
            }
            foreach (var item in all)
            {
                var seen = new HashSet<Guid>();
                Guid? current = item.Id;
                while (current is Guid currentId)
                {
                    if (!seen.Add(currentId))
                        throw new ArgumentException("Menu hierarchy cannot contain a cycle.");
                    current = positions[currentId].ParentMenuItemId;
                }
            }
            foreach (var system in all.Where(i => i.IsSystem))
            {
                if (!system.IsActive || !system.IsVisible)
                    throw new InvalidOperationException("System menus cannot be deactivated or hidden.");
                var position = positions[system.Id];
                if (!sectionsById[position.MenuSectionId].IsActive)
                    throw new InvalidOperationException("System menus must remain in an active section.");
                var seen = new HashSet<Guid>();
                var parentId = position.ParentMenuItemId;
                while (parentId is Guid currentParent)
                {
                    if (!seen.Add(currentParent))
                        throw new ArgumentException("Menu hierarchy cannot contain a cycle.");
                    var parent = byId[currentParent];
                    var parentPosition = positions[currentParent];
                    if (!parent.IsActive || !parent.IsVisible || parent.MenuType != MenuType.Group ||
                        parentPosition.MenuSectionId != position.MenuSectionId)
                        throw new InvalidOperationException("System menus must remain under active and visible parent menus.");
                    parentId = parentPosition.ParentMenuItemId;
                }
            }
            foreach (var item in all)
            {
                var position = positions[item.Id];
                if (item.MenuSectionId == position.MenuSectionId &&
                    item.ParentMenuItemId == position.ParentMenuItemId &&
                    item.SortOrder == position.SortOrder) continue;
                var oldValues = ItemSnapshot(item);
                var action = item.MenuSectionId != position.MenuSectionId ||
                             item.ParentMenuItemId != position.ParentMenuItemId ? "Moved" : "Reordered";
                item.Move(position.MenuSectionId, position.ParentMenuItemId, position.SortOrder, actor.UserId, now);
                repository.AddAudit(AuditEntry(ItemEntity, item.Id, action, oldValues, ItemSnapshot(item),
                    actor, now));
            }
            return all;
        }, ct);
        return items.OrderBy(i => i.SortOrder).ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
            .Select(MapItem).ToArray();
    }

    private async Task<NavigationActor> RequireActorAsync(CancellationToken ct) =>
        await identity.CurrentAsync(ct) ?? throw new UnauthorizedAccessException();

    private static void Require(NavigationActor actor, string permission)
    {
        if (!actor.Permissions.Contains(permission, StringComparer.Ordinal))
            throw new UnauthorizedAccessException();
        // Definitions and their audit history are instance-wide configuration.
        // A company-scoped navigation grant must not authorize changing other companies' menus.
        if (permission == "navigation.menus.read") return;
        var oversight = permission.EndsWith(".manage", StringComparison.Ordinal)
            ? "identity.group.write" : "identity.group.read";
        if (!actor.Permissions.Contains(oversight, StringComparer.Ordinal))
            throw new UnauthorizedAccessException();
    }

    private static void CheckVersion(byte[] current, byte[]? expected)
    {
        if (current.Length == 0) return;
        if (expected is null || !expected.SequenceEqual(current))
            throw new StaleNavigationRecordException();
    }

    private async Task<string[]> ValidatePermissionCodesAsync(string[]? requested, CancellationToken ct)
    {
        if (requested is null || requested.Length == 0) return [];
        if (requested.Length > 100) throw new ArgumentException("Assign at most 100 permissions to a menu item.");
        var codes = requested.Select(NavigationRules.NormalizePermissionCode).ToArray();
        if (codes.Distinct(StringComparer.Ordinal).Count() != codes.Length)
            throw new ArgumentException("Duplicate permission code.");
        var available = (await identity.PermissionsAsync(ct))
            .Where(p => p.IsActive)
            .Select(p => p.Code)
            .ToHashSet(StringComparer.Ordinal);
        var invalid = codes.FirstOrDefault(c => !available.Contains(c));
        if (invalid is not null)
            throw new ArgumentException($"Unknown or inactive permission: {invalid}.");
        return codes;
    }

    private static void ValidateRequestedRoute(MenuType menuType, string? route)
    {
        if (menuType != MenuType.InternalLink) return;
        var normalized = NavigationRules.NormalizeRoute(route);
        if (!NavigationRouteCatalog.IsRegistered(normalized))
            throw new ArgumentException("Internal routes must reference a registered frontend page.");
    }

    private static void ValidateParent(Guid sectionId, Guid? parentId, Guid? itemId, IReadOnlyList<MenuItem> items)
    {
        if (parentId is null) return;
        if (itemId.HasValue && parentId == itemId)
            throw new ArgumentException("A menu item cannot be its own parent.");
        var parent = items.SingleOrDefault(i => i.Id == parentId)
            ?? throw new ArgumentException("Parent menu item does not exist.");
        if (parent.MenuType != MenuType.Group)
            throw new ArgumentException("Only group menu items can have children.");
        if (parent.MenuSectionId != sectionId)
            throw new ArgumentException("Parent menu item must belong to the same section.");
        if (!itemId.HasValue) return;
        var seen = new HashSet<Guid>();
        MenuItem? current = parent;
        while (current is not null)
        {
            if (!seen.Add(current.Id))
                throw new ArgumentException("Menu hierarchy cannot contain a cycle.");
            if (current.Id == itemId) throw new ArgumentException("Menu hierarchy cannot contain a cycle.");
            current = current.ParentMenuItemId is Guid id
                ? items.SingleOrDefault(i => i.Id == id)
                : null;
        }
    }

    private static List<MenuItem> DescendantsOf(Guid rootId, IReadOnlyList<MenuItem> items)
    {
        var result = new List<MenuItem>();
        var queue = new Queue<Guid>();
        queue.Enqueue(rootId);
        var seen = new HashSet<Guid> { rootId };
        while (queue.Count > 0)
        {
            var parentId = queue.Dequeue();
            foreach (var child in items.Where(i => i.ParentMenuItemId == parentId))
            {
                if (!seen.Add(child.Id)) continue;
                result.Add(child);
                queue.Enqueue(child.Id);
            }
        }
        return result;
    }

    private static void EnsureParentChainAccessible(Guid sectionId, Guid? parentId, IReadOnlyList<MenuItem> items)
    {
        var seen = new HashSet<Guid>();
        var currentId = parentId;
        while (currentId is Guid id)
        {
            if (!seen.Add(id)) throw new ArgumentException("Menu hierarchy cannot contain a cycle.");
            var parent = items.SingleOrDefault(i => i.Id == id)
                ?? throw new ArgumentException("Parent menu item does not exist.");
            if (!parent.IsActive || !parent.IsVisible || parent.MenuType != MenuType.Group ||
                parent.MenuSectionId != sectionId)
                throw new InvalidOperationException("System menus must remain under active and visible parent menus.");
            currentId = parent.ParentMenuItemId;
        }
    }

    private static NavigationTreeResponse[] BuildTree(IReadOnlyList<MenuSection> sections,
        IReadOnlyList<MenuItem> items, HashSet<string> permissions)
    {
        var result = new List<NavigationTreeResponse>();
        foreach (var section in sections.Where(s => s.IsActive)
                     .OrderBy(s => s.SortOrder).ThenBy(s => s.Label, StringComparer.OrdinalIgnoreCase))
        {
            var sectionItems = items.Where(i => i.MenuSectionId == section.Id).ToList();
            if (sectionItems.Count == 0) continue;
            var nodes = sectionItems
                .Where(i => i.ParentMenuItemId is null)
                .OrderBy(i => i.SortOrder).ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
                .Select(i => BuildNode(i, sectionItems, permissions))
                .Where(n => n is not null)
                .Cast<NavigationTreeItem>()
                .ToArray();
            if (nodes.Length == 0) continue;
            result.Add(new NavigationTreeResponse(section.Id, section.Code, section.Label,
                section.Description, section.SortOrder, nodes));
        }
        return result.ToArray();
    }

    private static NavigationTreeItem? BuildNode(MenuItem item, IReadOnlyList<MenuItem> sectionItems,
        HashSet<string> permissions)
    {
        if (!item.IsActive || !item.IsVisible) return null;
        if (!PermissionsSatisfied(item, permissions)) return null;
        NavigationTreeItem[] children = [];
        if (item.MenuType == MenuType.Group)
        {
            children = sectionItems
                .Where(i => i.ParentMenuItemId == item.Id)
                .OrderBy(i => i.SortOrder).ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
                .Select(i => BuildNode(i, sectionItems, permissions))
                .Where(n => n is not null)
                .Cast<NavigationTreeItem>()
                .ToArray();
            if (children.Length == 0) return null;
        }
        return new NavigationTreeItem(item.Id, item.Code, item.Label, item.Description, item.Icon,
            item.Route, item.ExternalUrl, item.MenuType, item.PermissionMatchMode, item.SortOrder,
            item.IsSearchable, item.OpenInNewTab, children);
    }

    private static bool PermissionsSatisfied(MenuItem item, HashSet<string> permissions)
    {
        if (item.Permissions.Count == 0) return true;
        return item.PermissionMatchMode == PermissionMatchMode.All
            ? item.Permissions.All(p => permissions.Contains(p.PermissionCode))
            : item.Permissions.Any(p => permissions.Contains(p.PermissionCode));
    }

    private static MenuSectionResponse MapSection(MenuSection section, int itemCount) =>
        new(section.Id, section.Code, section.Label, section.Description, section.SortOrder, section.IsActive,
            itemCount, section.RowVersion);

    private static MenuItemResponse MapItem(MenuItem item) =>
        new(item.Id, item.Code, item.Label, item.Description, item.MenuSectionId, item.ParentMenuItemId,
            item.Icon, item.Route, item.ExternalUrl, item.MenuType, item.PermissionMatchMode,
            item.Permissions.Select(p => p.PermissionCode).Order(StringComparer.Ordinal).ToArray(),
            item.SortOrder, item.IsActive, item.IsVisible, item.IsSearchable, item.IsSystem,
            item.OpenInNewTab, item.RowVersion);

    private static string SectionSnapshot(MenuSection section) =>
        JsonSerializer.Serialize(new
        {
            section.Id, section.Code, section.Label, section.Description, section.SortOrder, section.IsActive
        }, AuditJson);

    private static string ItemSnapshot(MenuItem item) =>
        JsonSerializer.Serialize(new
        {
            item.Id, item.Code, item.Label, item.Description, item.MenuSectionId, item.ParentMenuItemId,
            item.Icon, item.Route, item.ExternalUrl, item.MenuType, item.PermissionMatchMode, item.SortOrder,
            item.IsActive, item.IsVisible, item.IsSearchable, item.IsSystem, item.OpenInNewTab,
            Permissions = item.Permissions.Select(p => p.PermissionCode).Order(StringComparer.Ordinal).ToArray()
        }, AuditJson);

    private static NavigationAuditLog AuditEntry(string entityType, Guid entityId, string action,
        string? oldValues, string? newValues, NavigationActor actor, DateTime now) =>
        new()
        {
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            OldValues = oldValues,
            NewValues = newValues,
            PerformedByUserId = actor.UserId,
            PerformedAtUtc = now,
            CorrelationId = actor.CorrelationId
        };
}

public sealed class StaleNavigationRecordException : Exception;
