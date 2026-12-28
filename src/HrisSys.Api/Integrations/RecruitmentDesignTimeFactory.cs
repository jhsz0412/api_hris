using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Recruitment.Infrastructure.Persistence;

namespace HrisSys.Api.Integrations;

internal sealed class RecruitmentDesignTimeFactory : IDesignTimeDbContextFactory<RecruitmentDbContext>
{
    public RecruitmentDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<RecruitmentDbContext>().UseSqlServer().Options);
}
