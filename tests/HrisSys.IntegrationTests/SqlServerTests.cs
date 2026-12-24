using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Identity.Infrastructure.Persistence.Repositories;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class SqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task EmployeeLinkIsUniqueAndVersionProtectsAgainstStaleWrites()
    {
        await using var database = await IdentityTestDatabase.CreateAsync();
        await using var sql = new SqlConnection(database.Connection);
        await sql.OpenAsync();
        var options = new DbContextOptionsBuilder<OrganizationDbContext>().UseSqlServer(sql).Options;
        await using var organization = new OrganizationDbContext(options);
        await using var transaction = await organization.Database.BeginTransactionAsync();
        await using var identity = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>().UseSqlServer(sql).Options);
        await identity.Database.UseTransactionAsync(transaction.GetDbTransaction());
        var employee = new Employee
        {
            EmployeeNumber = Guid.NewGuid().ToString(), FirstName = "Transaction", LastName = "Test",
            DepartmentId = await organization.Departments.Select(x => x.Id).FirstAsync(),
            PositionId = await organization.Positions.Select(x => x.Id).FirstAsync(),
            EmploymentTypeId = await organization.EmploymentTypes.Select(x => x.Id).FirstAsync(),
            EmploymentStatusId = await organization.EmploymentStatuses.Where(s => s.AllowsAccess).Select(x => x.Id).FirstAsync(),
            OriginalHireDate = new(2020, 1, 1), CurrentEmploymentStartDate = new(2020, 1, 1)
        };
        employee.Validate();
        organization.Employees.Add(employee);
        await organization.SaveChangesAsync();
        Assert.Equal(8, employee.RowVersion.Length);

        await using var other = new OrganizationDbContext(options);
        await other.Database.UseTransactionAsync(transaction.GetDbTransaction());
        var stale = await other.Employees.SingleAsync(e => e.Id == employee.Id);
        employee.PreferredName = "Current";
        await organization.SaveChangesAsync();
        stale.PreferredName = "Outdated";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync());

        var passwords = new PasswordService();
        User NewUser()
        {
            var user = new User { Username = Guid.NewGuid().ToString() };
            user.ChangePassword(passwords.Hash(Guid.NewGuid().ToString()));
            user.Configure(employee.Id, null, false);
            return user;
        }
        var account = NewUser();
        identity.Users.Add(account);
        await identity.SaveChangesAsync();
        Assert.Equal(8, account.RowVersion.Length);
        identity.Users.Add(NewUser());
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => identity.SaveChangesAsync());
        Assert.Equal(2601, Assert.IsType<SqlException>(duplicate.InnerException).Number);
        await transaction.RollbackAsync();
        Assert.False(await organization.Employees.AsNoTracking().AnyAsync(e => e.Id == employee.Id));
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task ConcurrentRefreshRotationCommitsOnlyOneReplacement()
    {
        await using var database = await IdentityTestDatabase.CreateAsync();
        await using var first = database.OpenIdentity();
        await using var second = database.OpenIdentity();
        var user = new User { Username = "rotation-test" };
        var now = DateTime.UtcNow;
        var session = new UserSession
        {
            UserId = user.Id, AuthenticatedAtUtc = now, LastActivityAtUtc = now, AbsoluteExpiresAtUtc = now.AddHours(1),
            AuthenticationMethod = "password", SecurityStampAtCreation = user.SecurityStamp, AccessVersion = user.AccessVersion()
        };
        var original = new RefreshToken { UserSessionId = session.Id, TokenHash = new string('A', 64), ExpiresAtUtc = now.AddMinutes(30) };
        first.AddRange(user, session, original);
        await first.SaveChangesAsync();
        var copies = await Task.WhenAll(first.RefreshTokens.SingleAsync(), second.RefreshTokens.SingleAsync());
        void Rotate(IdentityDbContext db, RefreshToken copy, char character)
        {
            var replacement = new RefreshToken { UserSessionId = session.Id, TokenHash = new string(character, 64), ExpiresAtUtc = original.ExpiresAtUtc };
            copy.ConsumedAtUtc = now;
            copy.ReplacedByTokenId = replacement.Id;
            db.Add(replacement);
        }
        Rotate(first, copies[0], 'B');
        Rotate(second, copies[1], 'C');
        var results = await Task.WhenAll(new IdentityRepository(first).TryRotateAsync(default),
            new IdentityRepository(second).TryRotateAsync(default));
        Assert.Single(results, success => success);
        await using var inspection = database.OpenIdentity();
        Assert.Equal(2, await inspection.RefreshTokens.CountAsync());
        var stored = await inspection.RefreshTokens.SingleAsync(t => t.Id == original.Id);
        Assert.NotNull(stored.ConsumedAtUtc);
        Assert.True(await inspection.RefreshTokens.AnyAsync(t => t.Id == stored.ReplacedByTokenId));
    }

}

internal sealed class IdentityTestDatabase : IAsyncDisposable
{
    public string Connection { get; } = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True;Database=HrisSys_IdentityTest_"
        + Guid.NewGuid().ToString("N");

    public IdentityDbContext OpenIdentity() =>
        new(new DbContextOptionsBuilder<IdentityDbContext>().UseSqlServer(Connection).Options);

    public static async Task<IdentityTestDatabase> CreateAsync()
    {
        var database = new IdentityTestDatabase();
        try
        {
            await using var organization = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
                .UseSqlServer(database.Connection).Options);
            await organization.Database.MigrateAsync();
            await new OrganizationSeeder(organization).SeedAsync();
            await using var identity = database.OpenIdentity();
            await identity.Database.MigrateAsync();
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await using var identity = OpenIdentity();
        await identity.Database.EnsureDeletedAsync();
    }
}
