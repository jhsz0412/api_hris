using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence;

public sealed class IdentitySeeder(IdentityDbContext db, IPasswordService passwords)
{
    private static Guid AdministratorId => AdministrationService.AdministratorId;
    private static Guid RoleId => AdministrationService.AdministratorRoleId;

    public async Task SeedAsync(string? initialPassword, CancellationToken ct = default)
    {
        await SeedGrantsAsync(ct);
        var role = await db.Roles.SingleAsync(r => r.Id == RoleId, ct);
        var administrator = await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Id == AdministratorId, ct);
        if (administrator is null)
        {
            if (string.IsNullOrWhiteSpace(initialPassword))
                throw new InvalidOperationException("Set HRIS_ADMIN_PASSWORD for initial setup.");
            administrator = new User
            {
                Id = AdministratorId, Username = "ADMINISTRATOR",
                PasswordHash = passwords.Hash(initialPassword)
            };
            db.Users.Add(administrator);
        }
        if (!administrator.Roles.Contains(role))
            administrator.ReplaceRoles([.. administrator.Roles, role]);

        await db.SaveChangesAsync(ct);
    }

    public async Task SeedGrantsAsync(CancellationToken ct = default)
    {
        var role = await db.Roles.Include(r => r.Permissions).SingleOrDefaultAsync(r => r.Id == RoleId, ct);
        if (role is null)
        {
            role = new Role { Id = RoleId, Name = "System Administrator" };
            db.Roles.Add(role);
        }
        var permissions = await db.Permissions.ToListAsync(ct);
        var grants = role.Permissions.ToList();
        foreach (var code in AdministrationService.InitialPermissions)
        {
            var permission = permissions.SingleOrDefault(p => p.Code == code);
            if (permission is null)
            {
                permission = new Permission { Code = code };
                db.Permissions.Add(permission);
            }
            if (!grants.Contains(permission)) grants.Add(permission);
        }
        if (grants.Count != role.Permissions.Count) role.ReplacePermissions(grants);
        await db.SaveChangesAsync(ct);
    }
}
