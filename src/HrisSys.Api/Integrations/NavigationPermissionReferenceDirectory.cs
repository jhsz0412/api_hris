using Identity.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Navigation.Infrastructure.Persistence;

namespace HrisSys.Api.Integrations;

public sealed class NavigationPermissionReferenceDirectory(NavigationDbContext db) : IPermissionReferenceDirectory
{
    public Task<bool> IsReferencedByNavigationAsync(string permissionCode, CancellationToken ct) =>
        db.MenuItemPermissions.AnyAsync(p => p.PermissionCode == permissionCode, ct);
}
