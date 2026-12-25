using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

public sealed class DepartmentIdentityUsage(IdentityDbContext db) : IDepartmentUsageDirectory
{
    public async Task<bool> IsReferencedByIdentityAsync(Guid departmentId, CancellationToken ct) =>
        await db.UserRoleScopes.AnyAsync(s => s.DepartmentId == departmentId, ct) ||
        await db.ServiceAccountPermissionScopes.AnyAsync(s => s.DepartmentId == departmentId, ct);
}
