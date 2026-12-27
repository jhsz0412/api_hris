using Leave.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HrisSys.Api.Integrations;

internal sealed class LeaveDesignTimeFactory : IDesignTimeDbContextFactory<LeaveDbContext>
{
    public LeaveDbContext CreateDbContext(string[] args)
    {
        // Schema generation needs a provider, but no application startup or live connection.
        var options = new DbContextOptionsBuilder<LeaveDbContext>().UseSqlServer().Options;
        return new LeaveDbContext(options);
    }
}
