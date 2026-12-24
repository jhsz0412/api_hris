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
            "ServiceAccountPermissions", "ServiceAccountPermissionScopes", "AuthenticationAuditLogs"
        })
            Assert.Contains($"CREATE TABLE [Identity].[{table}]", sql);
        Assert.Contains("IF NOT EXISTS", sql);
    }
}
