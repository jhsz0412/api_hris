using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PersonnelManagement.Infrastructure.Persistence;

namespace HrisSys.Api.Integrations;

internal sealed class PersonnelDesignTimeFactory : IDesignTimeDbContextFactory<PersonnelManagementDbContext>
{
    public PersonnelManagementDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PersonnelManagementDbContext>().UseSqlServer().Options);
}
