using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Timekeeping.Infrastructure.Persistence;

namespace HrisSys.Api.Integrations;

internal sealed class TimekeepingDesignTimeFactory : IDesignTimeDbContextFactory<TimekeepingDbContext>
{
    public TimekeepingDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TimekeepingDbContext>().UseSqlServer().Options);
}
