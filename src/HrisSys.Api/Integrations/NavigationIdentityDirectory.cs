using Identity.Application.Interfaces;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;

namespace HrisSys.Api.Integrations;

public sealed class NavigationIdentityDirectory(IAccessDirectory directory) : INavigationIdentityDirectory
{
    public async Task<NavigationActor?> CurrentAsync(CancellationToken ct)
    {
        var user = await directory.CurrentAsync(ct);
        return user is null
            ? null
            : new NavigationActor(user.Id, user.Username, user.Roles, user.Permissions,
                user.MustChangePassword, user.CorrelationId);
    }

    public async Task<NavigationPermissionOption[]> PermissionsAsync(CancellationToken ct) =>
        (await directory.PermissionsAsync(false, ct))
        .Select(p => new NavigationPermissionOption(p.Id, p.Code, p.Name, p.Module, p.Description, p.IsActive))
        .ToArray();

    public async Task<NavigationRoleOption[]> RolesAsync(CancellationToken ct) =>
        (await directory.RolesAsync(ct))
        .Select(r => new NavigationRoleOption(r.Id, r.Name, r.Description, r.IsActive, r.IsSystemRole,
            r.PermissionCodes))
        .ToArray();
}
