using Approvals.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HrisSys.Api.Integrations;

internal sealed class ApprovalsDesignTimeFactory : IDesignTimeDbContextFactory<ApprovalsDbContext>
{
    public ApprovalsDbContext CreateDbContext(string[] args)
    {
        // Schema generation needs a provider, but no application startup or live connection.
        var options = new DbContextOptionsBuilder<ApprovalsDbContext>().UseSqlServer().Options;
        return new ApprovalsDbContext(options);
    }
}
