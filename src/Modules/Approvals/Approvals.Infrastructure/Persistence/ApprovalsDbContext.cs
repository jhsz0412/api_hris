using Approvals.Domain;
using Microsoft.EntityFrameworkCore;

namespace Approvals.Infrastructure.Persistence;

public sealed class ApprovalsDbContext(DbContextOptions<ApprovalsDbContext> options) : DbContext(options)
{
    public DbSet<ApprovalApplicationType> ApplicationTypes => Set<ApprovalApplicationType>();
    public DbSet<ApprovalWorkflow> Workflows => Set<ApprovalWorkflow>();
    public DbSet<ApprovalRequest> Requests => Set<ApprovalRequest>();
    public DbSet<ApprovalAuditEvent> AuditEvents => Set<ApprovalAuditEvent>();
    public DbSet<ApprovalOutboxMessage> OutboxMessages => Set<ApprovalOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("Approvals");
        model.ApplyConfigurationsFromAssembly(typeof(ApprovalsDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardHistory();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardHistory();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void GuardHistory()
    {
        if (ChangeTracker.Entries<ApprovalApplicationType>().Any(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Application types are maintained by the code registry.");
        if (ChangeTracker.Entries<ApprovalAuditEvent>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Approval audit events are append-only.");
        if (ChangeTracker.Entries<ICompanyApprovalRecord>().Any(x => x.State == EntityState.Deleted))
            throw new InvalidOperationException("Approval records are retained as history.");
    }
}
