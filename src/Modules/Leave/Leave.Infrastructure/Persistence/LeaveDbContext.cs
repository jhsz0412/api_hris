using BuildingBlocks.Infrastructure;
using Leave.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Leave.Infrastructure.Persistence;

public sealed class LeaveDbContext(DbContextOptions<LeaveDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<LeaveTypeEligibility> LeaveTypeEligibilities => Set<LeaveTypeEligibility>();
    public DbSet<CompanyWorkweek> CompanyWorkweeks => Set<CompanyWorkweek>();
    public DbSet<LeaveHoliday> LeaveHolidays => Set<LeaveHoliday>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("Leave");
        model.ApplyConfigurationsFromAssembly(typeof(LeaveDbContext).Assembly);
    }
}
