using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace HrisSys.IntegrationTests;

public sealed class SqlServerTests
{
    [Fact, Trait("Category", "SqlServer")]
    public async Task EmployeeLinkIsUniqueAndVersionProtectsAgainstStaleWrites()
    {
        const string connection = "Server=localhost;Database=HrisSysDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
        await using var sql = new SqlConnection(connection);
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
            var user = new User { Username = Guid.NewGuid().ToString(), PasswordHash = passwords.Hash(Guid.NewGuid().ToString()) };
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
}
