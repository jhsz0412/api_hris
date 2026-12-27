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
    public DbSet<LeavePeriod> LeavePeriods => Set<LeavePeriod>();
    public DbSet<LeaveAccount> LeaveAccounts => Set<LeaveAccount>();
    public DbSet<LeaveLedgerEntry> LeaveLedgerEntries => Set<LeaveLedgerEntry>();
    public DbSet<LeaveApplication> Applications => Set<LeaveApplication>();
    public DbSet<LeaveAttachment> Attachments => Set<LeaveAttachment>();
    public DbSet<LeaveSubmissionIntent> SubmissionIntents => Set<LeaveSubmissionIntent>();
    public DbSet<LeaveApprovalReceipt> ApprovalReceipts => Set<LeaveApprovalReceipt>();
    public DbSet<LeaveApplicationEvent> ApplicationEvents => Set<LeaveApplicationEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("Leave");
        model.ApplyConfigurationsFromAssembly(typeof(LeaveDbContext).Assembly);
    }

    private void GuardLedgerAppendOnly()
    {
        if (ChangeTracker.Entries().Any(entry => entry.Entity is LeaveLedgerEntry or LeaveApprovalReceipt or LeaveApplicationEvent &&
            entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Leave ledger entries, approval receipts and status events are append-only.");
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardLedgerAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        GuardLedgerAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        GuardLedgerAppendOnly();
        return base.SaveChangesAsync(ct);
    }
}
