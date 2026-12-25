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
            AssignToAdministratorRole(user, role);
            db.Users.Add(user);
        }
        await EnsureAdministratorAccessAsync(role, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task SeedGrantsAsync(CancellationToken ct = default)
    {
        var role = await SynchronizeRegistryAsync(ct);
        await EnsureAdministratorAccessAsync(role, ct);
        await db.SaveChangesAsync(ct);
    }

    // Connect the default administrator account to the seeded employee record.
    // An employee link set through administration is preserved.
    public async Task LinkAdministratorEmployeeAsync(Guid employeeId, CancellationToken ct = default)
    {
        var admin = await db.Users.Include(u => u.Credential)
            .SingleOrDefaultAsync(u => u.Id == AdministrationService.AdministratorId, ct);
        if (admin is null || admin.EmployeeId.HasValue) return;
        admin.Configure(employeeId, admin.Email, admin.Credential?.MustChangePassword == true);
        await db.SaveChangesAsync(ct);
    }

    private static void AssignToAdministratorRole(User user, Role role)
    {
        var assignment = new UserRole { RoleId = role.Id, Role = role, UserId = user.Id };
        assignment.Scopes.Add(new UserRoleScope { UserRoleId = assignment.Id, ScopeType = ScopeType.Organization });
        user.Assignments.Add(assignment);
    }

    // Keep the default administrator account assigned to the full-access role on every seed.
    // Existing credentials, status and assignment identifiers are preserved.
    private async Task EnsureAdministratorAccessAsync(Role role, CancellationToken ct)
    {
        var admin = await db.Users.Include(u => u.Assignments).ThenInclude(a => a.Scopes)
            .SingleOrDefaultAsync(u => u.Id == AdministrationService.AdministratorId, ct);
        if (admin is null) return;
        var assignment = admin.Assignments.SingleOrDefault(a => a.RoleId == role.Id);
        if (assignment is null)
        {
            AssignToAdministratorRole(admin, role);
            return;
        }
        if (!assignment.Scopes.Any(s => s.ScopeType == ScopeType.Organization && s.DepartmentId is null))
            assignment.Scopes.Add(new UserRoleScope
            {
                UserRoleId = assignment.Id,
                ScopeType = ScopeType.Organization
            });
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
        role.IsActive = true;
        var permissions = await db.Permissions.ToListAsync(ct);
        var byCode = permissions.ToDictionary(p => p.Code, StringComparer.Ordinal);
        foreach (var code in AdministrationService.InitialPermissions)
        {
            if (byCode.TryGetValue(code, out _)) continue;
            var permission = new Permission { Code = code };
            var parts = code.Split('.');
            permission.Module = parts[0] switch
            {
                "identity" => "Identity",
                "navigation" => "Navigation",
                _ => "Organization"
            };
            permission.Name = $"{parts[^1]} {parts[^2]}";
            db.Permissions.Add(permission);
            permissions.Add(permission);
            byCode.Add(code, permission);
        }
        // The system administrator role is the full-access role: keep every registered
        // permission granted, including custom permissions that already exist in the database.
        if (role.Permissions.Count != permissions.Count || permissions.Any(p => !role.Permissions.Contains(p)))
            role.ReplacePermissions(permissions);
        if (!await db.AuditRetentionPolicies.AnyAsync(p => p.Id == AuditRetentionPolicy.SingletonId, ct))
            db.AuditRetentionPolicies.Add(new AuditRetentionPolicy());
        return role;
    }
}
