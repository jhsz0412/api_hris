using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure.Persistence;

public sealed class PersonnelManagementDbContext(
    DbContextOptions<PersonnelManagementDbContext> options,
    IHttpContextAccessor? http = null) : AuditedDbContext(options, http)
{
    public DbSet<ContractType> ContractTypes => Set<ContractType>();
    public DbSet<EmployeeMovementType> EmployeeMovementTypes => Set<EmployeeMovementType>();
    public DbSet<EmploymentContract> EmploymentContracts => Set<EmploymentContract>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("PersonnelManagement");
        model.ApplyConfigurationsFromAssembly(typeof(PersonnelManagementDbContext).Assembly);
    }
}
