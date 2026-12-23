using Identity.Application.Services;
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
        var version = (await db.Users.SingleAsync()).AccessVersion();
        db.ChangeTracker.Clear();
        await seed.SeedAsync(null);
        var user = await db.Users.SingleAsync();
        Assert.Equal(version, user.AccessVersion());
        Assert.True(passwords.Verify(user.PasswordHash, password));
        Assert.NotEqual(password, user.PasswordHash);
        Assert.Equal(AdministrationService.InitialPermissions.Length, Assert.Single(user.Roles).Permissions.Count);
    }

    [Fact]
    public void SqlServerMigrationMatchesModelAndProducesIdempotentSql()
    {
        using var db = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlServer("Server=localhost;Database=HrisSysScriptOnly;Integrated Security=True").Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        foreach (var table in new[] { "Users", "Roles", "Permissions", "UserRoles", "RolePermissions", "RevokedTokens" })
            Assert.Contains($"CREATE TABLE [{table}]", sql);
        Assert.Contains("IF NOT EXISTS", sql);
    }
}
