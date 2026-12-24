namespace Navigation.Domain.Entities;

public sealed class MenuItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Code { get; private set; } = "";
    public string Label { get; private set; } = "";
    public string? Description { get; private set; }
    public Guid MenuSectionId { get; private set; }
    public Guid? ParentMenuItemId { get; private set; }
    public string Icon { get; private set; } = "";
    public string? Route { get; private set; }
    public string? ExternalUrl { get; private set; }
    public MenuType MenuType { get; private set; }
    public PermissionMatchMode PermissionMatchMode { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;
    public bool IsVisible { get; private set; } = true;
    public bool IsSearchable { get; private set; } = true;
    public bool IsSystem { get; private set; }
    public bool OpenInNewTab { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public List<MenuItemPermission> Permissions { get; } = [];

    public static MenuItem Create(string code, string label, string? description, Guid menuSectionId,
        Guid? parentMenuItemId, string icon, string? route, string? externalUrl, MenuType menuType,
        PermissionMatchMode permissionMatchMode, int sortOrder, bool isActive, bool isVisible, bool isSearchable,
        bool openInNewTab, bool isSystem, Guid? actorId, DateTime now, Guid? id = null)
    {
        var item = new MenuItem { Id = id ?? Guid.NewGuid(), IsSystem = isSystem };
        item.Apply(code, label, description, menuSectionId, parentMenuItemId, icon, route, externalUrl, menuType,
            permissionMatchMode, sortOrder, isActive, isVisible, isSearchable, openInNewTab);
        item.CreatedAtUtc = now;
        item.CreatedByUserId = actorId;
        return item;
    }

    public void Update(string code, string label, string? description, Guid menuSectionId, Guid? parentMenuItemId,
        string icon, string? route, string? externalUrl, MenuType menuType, PermissionMatchMode permissionMatchMode,
        int sortOrder, bool isActive, bool isVisible, bool isSearchable, bool openInNewTab, Guid? actorId, DateTime now)
    {
        Apply(code, label, description, menuSectionId, parentMenuItemId, icon, route, externalUrl, menuType,
            permissionMatchMode, sortOrder, isActive, isVisible, isSearchable, openInNewTab);
        UpdatedAtUtc = now;
        UpdatedByUserId = actorId;
    }

    public void Move(Guid menuSectionId, Guid? parentMenuItemId, int sortOrder, Guid? actorId, DateTime now)
    {
        if (menuSectionId == Guid.Empty) throw new ArgumentException("Menu section is required.");
        if (parentMenuItemId == Id) throw new ArgumentException("A menu item cannot be its own parent.");
        if (sortOrder < 0) throw new ArgumentException("Sort order cannot be negative.");
        MenuSectionId = menuSectionId;
        ParentMenuItemId = parentMenuItemId;
        SortOrder = sortOrder;
        UpdatedAtUtc = now;
        UpdatedByUserId = actorId;
    }

    public void MoveToSection(Guid menuSectionId, Guid? actorId, DateTime now)
    {
        if (menuSectionId == Guid.Empty) throw new ArgumentException("Menu section is required.");
        MenuSectionId = menuSectionId;
        UpdatedAtUtc = now;
        UpdatedByUserId = actorId;
    }

    public void SetPermissions(IEnumerable<string> codes)
    {
        var desired = codes.Select(NavigationRules.NormalizePermissionCode).Distinct(StringComparer.Ordinal).ToArray();
        Permissions.RemoveAll(p => !desired.Contains(p.PermissionCode, StringComparer.Ordinal));
        foreach (var code in desired)
            if (!Permissions.Any(p => p.PermissionCode == code))
                Permissions.Add(new MenuItemPermission { MenuItemId = Id, PermissionCode = code });
    }

    private void Apply(string code, string label, string? description, Guid menuSectionId, Guid? parentMenuItemId,
        string icon, string? route, string? externalUrl, MenuType menuType,
        PermissionMatchMode permissionMatchMode, int sortOrder, bool isActive, bool isVisible, bool isSearchable,
        bool openInNewTab)
    {
        if (!Enum.IsDefined(menuType)) throw new ArgumentException("Unknown menu type.");
        if (!Enum.IsDefined(permissionMatchMode)) throw new ArgumentException("Unknown permission match mode.");
        if (menuSectionId == Guid.Empty) throw new ArgumentException("Menu section is required.");
        if (parentMenuItemId == Id) throw new ArgumentException("A menu item cannot be its own parent.");
        if (sortOrder < 0) throw new ArgumentException("Sort order cannot be negative.");

        Code = NavigationRules.NormalizeCode(code);
        Label = NavigationRules.NormalizeLabel(label);
        Description = NavigationRules.NormalizeText(description, 500, "Description");
        MenuSectionId = menuSectionId;
        ParentMenuItemId = parentMenuItemId;
        Icon = NavigationRules.NormalizeIcon(icon);
        MenuType = menuType;
        PermissionMatchMode = permissionMatchMode;
        SortOrder = sortOrder;
        IsActive = isActive;
        IsVisible = isVisible;
        IsSearchable = isSearchable;

        switch (menuType)
        {
            case MenuType.Group:
                if (!string.IsNullOrWhiteSpace(route) || !string.IsNullOrWhiteSpace(externalUrl))
                    throw new ArgumentException("Group menus cannot define a route or external URL.");
                if (openInNewTab) throw new ArgumentException("Group menus cannot open in a new tab.");
                Route = null;
                ExternalUrl = null;
                OpenInNewTab = false;
                break;
            case MenuType.InternalLink:
                if (!string.IsNullOrWhiteSpace(externalUrl))
                    throw new ArgumentException("Internal links cannot define an external URL.");
                Route = NavigationRules.NormalizeRoute(route);
                ExternalUrl = null;
                OpenInNewTab = openInNewTab;
                break;
            case MenuType.ExternalLink:
                if (!string.IsNullOrWhiteSpace(route))
                    throw new ArgumentException("External links cannot define an internal route.");
                Route = null;
                ExternalUrl = NavigationRules.NormalizeExternalUrl(externalUrl);
                OpenInNewTab = openInNewTab;
                break;
        }
    }
}
