using System.Diagnostics;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence;

public sealed class IdentityAccessDirectory(IdentityDbContext db, CurrentAccess current,
    IHttpContextAccessor? http = null) : IAccessDirectory
{
    public Task<AccessDirectoryUser?> CurrentAsync(CancellationToken ct)
    {
        if (!current.SessionId.HasValue) return Task.FromResult<AccessDirectoryUser?>(null);
        var correlation = Activity.Current?.TraceId.ToString() ?? http?.HttpContext?.TraceIdentifier;
        var permissions = current.Grants.Select(g => g.Permission).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        var roles = current.Roles.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return Task.FromResult<AccessDirectoryUser?>(new(current.Id, current.Username, roles, permissions,
            current.MustChangePassword, correlation));
    }

    public async Task<AccessDirectoryRole[]> RolesAsync(CancellationToken ct)
    {
        var companyIds = current.SelectedCompanyIds.Length > 0 ? current.SelectedCompanyIds : current.CompanyId is Guid company ? [company] : [];
        var roles = await db.Roles.AsNoTracking().Include(r => r.Permissions)
            .Where(r => r.IsActive && companyIds.Contains(r.CompanyId)).OrderBy(r => r.Name).ToListAsync(ct);
        return roles.Select(r => new AccessDirectoryRole(r.Id, r.Name, r.Description, r.IsActive, r.IsSystemRole,
            r.Permissions.Where(p => p.IsActive).Select(p => p.Code).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).ToArray())).ToArray();
    }

    public async Task<AccessDirectoryPermission[]> PermissionsAsync(bool includeInactive, CancellationToken ct)
    {
        var query = db.Permissions.AsNoTracking();
        if (!includeInactive) query = query.Where(p => p.IsActive);
        var items = await query.OrderBy(p => p.Code).ToListAsync(ct);
        return items.Select(p => new AccessDirectoryPermission(p.Id, p.Code, p.Name, p.Module, p.Description,
            p.IsActive)).ToArray();
    }
}
