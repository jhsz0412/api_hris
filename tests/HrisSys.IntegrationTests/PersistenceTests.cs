using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HrisSys.IntegrationTests;

public sealed class PersistenceTests
{
    [Fact]
    public async Task ReseedingPreservesCredentialsAndSessionVersion()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var passwords = new PasswordService();
        var password = Guid.NewGuid().ToString();
        await using var db = new IdentityDbContext(options);
        var seed = new IdentitySeeder(db, passwords);
        await seed.SeedAsync(password);
        var admin = await db.Users.Include(u => u.Assignments).ThenInclude(a => a.Role).SingleAsync();
        var assignmentId = Assert.Single(admin.Assignments).Id;
        var scopeId = Assert.Single(admin.Assignments.Single().Scopes).Id;
        admin.SetActive(false, "Maintenance");
        await db.SaveChangesAsync();
        var version = admin.AccessVersion();
        db.ChangeTracker.Clear();
        await seed.SeedAsync(null);
        var user = await db.Users.Include(u => u.Credential)
            .Include(u => u.Assignments).ThenInclude(a => a.Scopes)
            .Include(u => u.Assignments).ThenInclude(a => a.Role).ThenInclude(r => r.Permissions).SingleAsync();
        Assert.False(user.IsActive);
        var assignment = Assert.Single(user.Assignments);
        Assert.Equal(assignmentId, assignment.Id);
        Assert.Equal(scopeId, Assert.Single(assignment.Scopes).Id);
        Assert.Equal(ScopeType.Organization, assignment.Scopes.Single().ScopeType);
        Assert.Equal(version, user.AccessVersion());
        Assert.True(passwords.Verify(user.Credential!.PasswordHash, password));
        Assert.NotEqual(password, user.Credential!.PasswordHash);
        Assert.Equal(AdministrationService.InitialPermissions.Length, assignment.Role.Permissions.Count);
        Assert.Contains(assignment.Role.Permissions, p => p.Code == "identity.permissions.manage" && p.IsActive);
        Assert.Contains(assignment.Role.Permissions, p => p.Code == CompanySecurity.GroupRead && p.IsActive);
        Assert.Contains(assignment.Role.Permissions, p => p.Code == CompanySecurity.GroupWrite && p.IsActive);
    }

    [Fact]
    public async Task ReseedingPreservesCustomPermissionsAndEditedMetadata()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new IdentityDbContext(options);
        var seed = new IdentitySeeder(db, new PasswordService());
        await seed.SeedAsync(Guid.NewGuid().ToString());

        var seeded = await db.Permissions.SingleAsync(p => p.Code == "identity.permissions.read");
        seeded.Name = "Browse permissions";
        seeded.Module = "Security";
        seeded.Description = "Edited through administration.";
        var custom = new Permission
        {
            Code = "reports.custom.read",
            Name = "Custom report",
            Module = "Reporting",
            Description = "Custom permission",
            IsActive = false
        };
        db.Permissions.Add(custom);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await seed.SeedAsync(null);

        var permissions = await db.Permissions.ToListAsync();
        Assert.Contains(permissions, p => p.Code == "identity.permissions.manage" && p.IsActive);
        Assert.Contains(permissions, p => p.Code == "reports.custom.read" && !p.IsActive && p.Name == "Custom report");
        var edited = permissions.Single(p => p.Code == "identity.permissions.read");
        Assert.Equal("Browse permissions", edited.Name);
        Assert.Equal("Security", edited.Module);
        Assert.Equal("Edited through administration.", edited.Description);
        var administratorRole = await db.Roles.Include(r => r.Permissions)
            .SingleAsync(r => r.Id == AdministrationService.AdministratorRoleId);
        Assert.True(administratorRole.IsActive);
        Assert.Equal(AdministrationService.InitialPermissions.Length + 1, administratorRole.Permissions.Count);
        Assert.Contains(administratorRole.Permissions, p => p.Code == "reports.custom.read");
    }

    [Fact]
    public async Task ReseedingRestoresAdministratorFullAccess()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new IdentityDbContext(options);
        var seed = new IdentitySeeder(db, new PasswordService());
        await seed.SeedAsync(Guid.NewGuid().ToString());

        var role = await db.Roles.Include(r => r.Permissions)
            .SingleAsync(r => r.Id == AdministrationService.AdministratorRoleId);
        role.ReplacePermissions(role.Permissions.Where(p => p.Code != "identity.permissions.manage"));
        role.IsActive = false;
        db.Permissions.Add(new Permission
        {
            Code = "reports.export.all",
            Name = "Export all reports",
            Module = "Reporting"
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await seed.SeedGrantsAsync();

        var synchronized = await db.Roles.Include(r => r.Permissions)
            .SingleAsync(r => r.Id == AdministrationService.AdministratorRoleId);
        Assert.True(synchronized.IsActive);
        Assert.True(synchronized.IsSystemRole);
        Assert.Equal(AdministrationService.InitialPermissions.Length + 1, synchronized.Permissions.Count);
        Assert.Contains(synchronized.Permissions, p => p.Code == "identity.permissions.manage");
        Assert.Contains(synchronized.Permissions, p => p.Code == "reports.export.all");
    }

    [Fact]
    public async Task ReseedingRestoresAdministratorRoleAssignmentAndScope()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new IdentityDbContext(options);
        var seed = new IdentitySeeder(db, new PasswordService());
        await seed.SeedAsync(Guid.NewGuid().ToString());

        db.UserRoleScopes.RemoveRange(await db.UserRoleScopes.ToListAsync());
        db.UserRoles.RemoveRange(await db.UserRoles.ToListAsync());
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await seed.SeedGrantsAsync();

        var admin = await db.Users.Include(u => u.Assignments).ThenInclude(a => a.Scopes)
            .Include(u => u.Assignments).ThenInclude(a => a.Role).ThenInclude(r => r.Permissions)
            .SingleAsync(u => u.Id == AdministrationService.AdministratorId);
        var assignment = Assert.Single(admin.Assignments);
        Assert.Equal(AdministrationService.AdministratorRoleId, assignment.RoleId);
        Assert.Contains(assignment.Scopes, s => s.ScopeType == ScopeType.Organization && s.DepartmentId is null);
        Assert.Equal(AdministrationService.InitialPermissions.Length, assignment.Role.Permissions.Count);
    }

    [Fact]
    public async Task EmployeeLinkConnectsAdministratorWithoutChangingCredential()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var passwords = new PasswordService();
        var password = Guid.NewGuid().ToString();
        await using var db = new IdentityDbContext(options);
        var seed = new IdentitySeeder(db, passwords);
        await seed.SeedAsync(password);
        var employeeId = Guid.NewGuid();

        await seed.LinkAdministratorEmployeeAsync(employeeId);

        db.ChangeTracker.Clear();
        var admin = await db.Users.Include(u => u.Credential)
            .SingleAsync(u => u.Id == AdministrationService.AdministratorId);
        Assert.Equal(employeeId, admin.EmployeeId);
        var membership = await db.CompanyMemberships.SingleAsync(m => m.PrincipalId == admin.Id && !m.IsService);
        Assert.Equal(employeeId, membership.EmployeeId);
        Assert.True(passwords.Verify(admin.Credential!.PasswordHash, password));

        var otherEmployeeId = Guid.NewGuid();
        await seed.LinkAdministratorEmployeeAsync(otherEmployeeId);
        db.ChangeTracker.Clear();
        var unchanged = await db.Users.SingleAsync(u => u.Id == AdministrationService.AdministratorId);
        Assert.Equal(employeeId, unchanged.EmployeeId);
        var unchangedMembership = await db.CompanyMemberships.SingleAsync(m => m.PrincipalId == unchanged.Id && !m.IsService);
        Assert.Equal(employeeId, unchangedMembership.EmployeeId);
    }

    [Fact]
    public void SqlServerMigrationMatchesModelAndProducesIdempotentSql()
    {
        using var db = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlServer("Server=localhost;Database=HrisSysScriptOnly;Integrated Security=True").Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        Assert.Contains("CREATE TABLE [Identity].[Users]", sql);
        Assert.Contains("FK_Users_Employees_EmployeeId", sql);
        foreach (var table in new[]
        {
            "UserPasswordCredentials", "UserRoleScopes", "UserSessions", "RefreshTokens",
            "AccountActionTokens", "UserMfaMethods", "MfaRecoveryCodes", "AuthenticationChallenges",
            "ExternalIdentityProviders", "UserExternalLogins", "ServiceAccounts", "ServiceAccountCredentials",
            "ServiceAccountPermissions", "ServiceAccountPermissionScopes", "AuthenticationAuditLogs", "AuditRetentionPolicies"
        })
            Assert.Contains($"CREATE TABLE [Identity].[{table}]", sql);
        Assert.Contains("IF NOT EXISTS", sql);
    }
}
