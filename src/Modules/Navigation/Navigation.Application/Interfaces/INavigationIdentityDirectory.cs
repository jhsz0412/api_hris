using Navigation.Application.DTOs;

namespace Navigation.Application.Interfaces;

public sealed record NavigationActor(
    Guid UserId,
    string Username,
    string[] Roles,
    string[] Permissions,
    bool MustChangePassword,
    string? CorrelationId = null);

public interface INavigationIdentityDirectory
{
    Task<NavigationActor?> CurrentAsync(CancellationToken ct);
    Task<NavigationPermissionOption[]> PermissionsAsync(CancellationToken ct);
    Task<NavigationRoleOption[]> RolesAsync(CancellationToken ct);
}
