using Microsoft.EntityFrameworkCore;
using Navigation.Domain.Entities;

namespace Navigation.Infrastructure.Persistence;

public sealed class NavigationDbContext(DbContextOptions<NavigationDbContext> options) : DbContext(options)
{
    public DbSet<MenuSection> MenuSections => Set<MenuSection>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<MenuItemPermission> MenuItemPermissions => Set<MenuItemPermission>();
    public DbSet<NavigationAuditLog> NavigationAuditLogs => Set<NavigationAuditLog>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("Navigation");
        model.ApplyConfigurationsFromAssembly(typeof(NavigationDbContext).Assembly);
    }

    public override int SaveChanges()
    {
        GuardAppendOnlyAudit();
        return base.SaveChanges();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAppendOnlyAudit();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        GuardAppendOnlyAudit();
        return base.SaveChangesAsync(ct);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        GuardAppendOnlyAudit();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    private void GuardAppendOnlyAudit()
    {
        if (ChangeTracker.Entries<NavigationAuditLog>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Navigation audit records are append-only.");
    }
}
