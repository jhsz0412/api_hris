using Identity.Application.Services;
using Identity.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence;

// Creates a login for each seeded employee account. Every seeded user gets:
//  - a password credential with the shared default password,
//  - a company membership linked to the employee record, and
//  - a company-scoped "Employee" role with self-service permissions.
// Existing usernames, passwords and grants are never overwritten.
public sealed class DefaultUserAccountSeeder(IdentityDbContext db)
{
    public const string DefaultPassword = "Hris@123!!Hris";
    private const string EmployeeRoleName = "Employee";

    // The default password meets the interactive minimum length. The hash format
    // matches PasswordService so normal sign-in verification works.
    private readonly PasswordHasher<string> hasher = new();

    public static readonly string[] EmployeePermissionCodes =
    [
        "approvals.inbox.read",
        "approvals.tasks.decide",
        "employees.documents.self.read",
        "employees.documents.self.manage",
        "employee-relations.notices.my",
        "leave.applications.read",
        "leave.applications.manage",
        "leave.applications.cancel",
        "leave.balances.read",
        "offboarding.self.own",
        "onboarding.self.own",
        "performance.self.own",
        "benefits.self.own",
        "recruitment.interviews.own",
        "recruitment.opportunities.own",
        "scheduling.mine.read",
        "scheduling.changes.read",
        "scheduling.changes.manage",
        "scheduling.changes.cancel"
    ];

    public async Task SeedAsync(
        IReadOnlyCollection<(Guid CompanyId, string CompanyCode, Guid EmployeeId, string Username, string Email)> accounts,
        CancellationToken ct = default)
    {
        if (accounts.Count == 0) return;

        var permissionCodes = EmployeePermissionCodes.ToHashSet(StringComparer.Ordinal);
        var permissions = (await db.Permissions.ToListAsync(ct)).Where(p => permissionCodes.Contains(p.Code)).ToArray();
        var roleByCompany = new Dictionary<Guid, Role>();
        foreach (var companyId in accounts.Select(a => a.CompanyId).Distinct())
        {
            var role = await db.Roles.Include(r => r.Permissions)
                .SingleOrDefaultAsync(r => r.CompanyId == companyId && r.NormalizedName == EmployeeRoleName.ToUpperInvariant(), ct);
            if (role is null)
            {
                role = new Role
                {
                    CompanyId = companyId,
                    Name = EmployeeRoleName,
                    Description = "Self-service access for company employees."
                };
                db.Roles.Add(role);
            }
            if (role.Permissions.Count != permissions.Length || permissions.Any(p => !role.Permissions.Contains(p)))
                role.ReplacePermissions(permissions);
            roleByCompany[companyId] = role;
        }
        await db.SaveChangesAsync(ct);

        var createdUserIds = new Dictionary<Guid, Guid>();
        foreach (var account in accounts)
        {
            var normalized = Normalize(account.Username);
            if (await db.Users.AnyAsync(u => u.NormalizedUsername == normalized, ct)) continue;
            var user = new User { Username = account.Username };
            user.ChangePassword(hasher.HashPassword(string.Empty, DefaultPassword));
            user.Configure(account.EmployeeId, account.Email, false);
            db.Users.Add(user);
            createdUserIds[account.EmployeeId] = user.Id;
        }
        await db.SaveChangesAsync(ct);

        var adminId = AdministrationService.AdministratorId;
        var hasAdministrator = await db.Users.AnyAsync(u => u.Id == adminId, ct);
        foreach (var companyId in accounts.Select(a => a.CompanyId).Distinct())
        {
            if (hasAdministrator && !await db.CompanyMemberships
                    .AnyAsync(m => m.PrincipalId == adminId && m.CompanyId == companyId && !m.IsService, ct))
                db.CompanyMemberships.Add(new CompanyMembership { PrincipalId = adminId, CompanyId = companyId });
        }

        foreach (var account in accounts)
        {
            var userId = createdUserIds.TryGetValue(account.EmployeeId, out var createdId)
                ? createdId
                : await db.Users.Where(u => u.NormalizedUsername == Normalize(account.Username))
                    .Select(u => u.Id).SingleAsync(ct);
            if (!await db.CompanyMemberships
                    .AnyAsync(m => m.PrincipalId == userId && m.CompanyId == account.CompanyId && !m.IsService, ct))
                db.CompanyMemberships.Add(new CompanyMembership
                {
                    PrincipalId = userId,
                    CompanyId = account.CompanyId,
                    EmployeeId = account.EmployeeId
                });
            var role = roleByCompany[account.CompanyId];
            if (await db.UserRoles.AnyAsync(r => r.UserId == userId && r.RoleId == role.Id && r.CompanyId == account.CompanyId, ct))
                continue;
            var assignment = new UserRole
            {
                CompanyId = account.CompanyId,
                UserId = userId,
                RoleId = role.Id,
                Role = role
            };
            assignment.Scopes.Add(new UserRoleScope { UserRoleId = assignment.Id, ScopeType = ScopeType.Organization });
            db.UserRoles.Add(assignment);
        }
        await db.SaveChangesAsync(ct);
    }

    private static string Normalize(string username) => username.Trim().ToUpperInvariant();
}
