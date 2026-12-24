using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence;

public sealed class IdentitySeeder(IdentityDbContext db, IPasswordService passwords)
{
    public async Task SeedAsync(string? initialPassword, CancellationToken ct = default)
    {
        var adminId = AdministrationService.AdministratorId;
        var exists = await db.Users.AnyAsync(u => u.Id == adminId, ct);
        string? hash = null;
        if (!exists)
        {
            if (string.IsNullOrWhiteSpace(initialPassword))
                throw new InvalidOperationException("Set HRIS_ADMIN_PASSWORD for initial setup.");
            hash = passwords.Hash(initialPassword);
        }
        var role = await SynchronizeRegistryAsync(ct);
        if (hash is not null)
        {
            var user = new User { Id = adminId, Username = "ADMINISTRATOR" };
            user.ChangePassword(hash);
            var assignment = new UserRole { RoleId = role.Id, Role = role, UserId = user.Id };
            assignment.Scopes.Add(new UserRoleScope { UserRoleId = assignment.Id, ScopeType = ScopeType.Organization });
            user.Assignments.Add(assignment);
            db.Users.Add(user);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task SeedGrantsAsync(CancellationToken ct = default)
    {
        await SynchronizeRegistryAsync(ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Role> SynchronizeRegistryAsync(CancellationToken ct)
    {
        var role = await db.Roles.Include(r => r.Permissions)
            .SingleOrDefaultAsync(r => r.Id == AdministrationService.AdministratorRoleId, ct);
        if (role is null)
        {
            role = new Role { Id = AdministrationService.AdministratorRoleId, Name = "System Administrator" };
            db.Roles.Add(role);
        }
        role.IsSystemRole = true;
        var permissions = (await db.Permissions.ToListAsync(ct)).ToDictionary(p => p.Code);
        var grants = role.Permissions.ToList();
        foreach (var permission in permissions.Values)
            permission.IsActive = AdministrationService.InitialPermissions.Contains(permission.Code, StringComparer.Ordinal);
        foreach (var code in AdministrationService.InitialPermissions)
        {
            if (!permissions.TryGetValue(code, out var permission))
            {
                permission = new Permission { Code = code };
                db.Permissions.Add(permission);
            }
            var parts = code.Split('.');
            permission.Module = parts[0] switch
            {
                "identity" => "Identity",
                "navigation" => "Navigation",
                _ => "Organization"
            };
            permission.Name = $"{parts[^1]} {parts[^2]}";
            if (!grants.Contains(permission)) grants.Add(permission);
        }
        if (grants.Count != role.Permissions.Count) role.ReplacePermissions(grants);
        return role;
    }
}
