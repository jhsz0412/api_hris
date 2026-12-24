namespace Navigation.Domain.Entities;

public sealed class MenuItemPermission
{
    public Guid MenuItemId { get; init; }
    public string PermissionCode { get; init; } = "";
}
