namespace Identity.Application.Interfaces;

public sealed record AccessDirectoryUser(
    Guid Id,
    string Username,
    string[] Roles,
    string[] Permissions,
    bool MustChangePassword,
    string? CorrelationId = null);

public sealed record AccessDirectoryPermission(
    Guid Id,
    string Code,
    string Name,
    string Module,
    string? Description,
    bool IsActive);

public sealed record AccessDirectoryRole(
    Guid Id,
    string Name,
    string? Description,
    bool IsActive,
    bool IsSystemRole,
    string[] PermissionCodes);

public interface IAccessDirectory
{
    Task<AccessDirectoryUser?> CurrentAsync(CancellationToken ct);
    Task<AccessDirectoryRole[]> RolesAsync(CancellationToken ct);
    Task<AccessDirectoryPermission[]> PermissionsAsync(bool includeInactive, CancellationToken ct);
}
