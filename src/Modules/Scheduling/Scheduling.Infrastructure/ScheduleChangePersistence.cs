using Microsoft.EntityFrameworkCore;
using Scheduling.Domain;

namespace Scheduling.Infrastructure;

public sealed partial class SchedulingDbContext
{
    public DbSet<ScheduleChangeApplication> ScheduleChanges => Set<ScheduleChangeApplication>();
    public DbSet<ScheduleChangeEvent> ScheduleChangeEvents => Set<ScheduleChangeEvent>();
    public DbSet<ScheduleChangeReceipt> ScheduleChangeReceipts => Set<ScheduleChangeReceipt>();

    private static void ConfigureScheduleChanges(ModelBuilder model)
    {
        model.Entity<EmployeeScheduleDay>().HasAlternateKey(day => new { day.CompanyId, day.EmployeeId, day.Id });
        model.Entity<ScheduleChangeApplication>(b =>
        {
            b.ToTable("ScheduleChangeApplications");
            b.HasAlternateKey(row => new { row.CompanyId, row.Id });
            b.HasOne<SchedulingEmployment>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.EmployeeId }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<EmployeeScheduleDay>().WithMany().HasForeignKey(row => new { row.CompanyId, row.EmployeeId, Id = row.OriginalRevisionId })
                .HasPrincipalKey(row => new { row.CompanyId, row.EmployeeId, row.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ShiftDefinition>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.ProposedShiftRevisionId })
                .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.NoAction);
            b.Property(row => row.RowVersion).IsRowVersion();
            b.Property(row => row.Reason).HasMaxLength(500);
            b.Property(row => row.Conflict).HasMaxLength(500);
            b.HasIndex(row => new { row.CompanyId, row.EmployeeId, row.WorkDate });
            b.HasIndex(row => new { row.CompanyId, row.SubmissionKey }).IsUnique().HasFilter("[SubmissionKey] IS NOT NULL");
            b.HasIndex(row => new { row.ApprovalStatus, row.NextAttemptAtUtc });
        });
        model.Entity<ScheduleChangeEvent>(b =>
        {
            b.ToTable("ScheduleChangeEvents");
            b.Property(row => row.Event).HasMaxLength(60);
            b.Property(row => row.Details).HasMaxLength(500);
            b.HasOne<ScheduleChangeApplication>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.ApplicationId })
                .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<ScheduleChangeReceipt>(b =>
        {
            b.ToTable("ScheduleChangeReceipts");
            b.HasKey(row => new { row.CompanyId, row.EventId });
            b.HasOne<ScheduleChangeApplication>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.ApplicationId })
                .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.NoAction);
        });
    }
}

internal sealed partial class SchedulingStore
{
    public Task<ScheduleChangeApplication?> ChangeAsync(Guid company, Guid application, bool track, CancellationToken ct) =>
        (track ? db.ScheduleChanges.AsTracking() : db.ScheduleChanges.AsNoTracking())
            .SingleOrDefaultAsync(row => row.CompanyId == company && row.Id == application, ct);
    public Task<ScheduleChangeApplication[]> ChangesAsync(Guid company, Guid? employee, Guid? author, bool all, CancellationToken ct) =>
        db.ScheduleChanges.AsNoTracking().Where(row => row.CompanyId == company &&
            (all || row.EmployeeId == employee || row.AuthorUserId == author)).OrderByDescending(row => row.CreatedAtUtc).Take(100).ToArrayAsync(ct);
    public Task<ScheduleChangeApplication[]> ActiveChangesAsync(Guid company, Guid employee, Guid exceptId, CancellationToken ct) =>
        db.ScheduleChanges.AsNoTracking().Where(row => row.CompanyId == company && row.EmployeeId == employee && row.Id != exceptId &&
            (row.ApprovalStatus == ScheduleApprovalStatus.SubmissionPending || row.ApprovalStatus == ScheduleApprovalStatus.Pending)).ToArrayAsync(ct);
    public Task<ScheduleChangeEvent[]> HistoryAsync(Guid company, Guid application, CancellationToken ct) =>
        db.ScheduleChangeEvents.AsNoTracking().Where(row => row.CompanyId == company && row.ApplicationId == application)
            .OrderBy(row => row.OccurredAtUtc).ThenBy(row => row.Id).ToArrayAsync(ct);
    public async Task<(Guid Company, Guid Application)[]> DueChangesAsync(DateTime utc, CancellationToken ct) =>
        (await db.ScheduleChanges.AsNoTracking().Where(row => row.ApprovalStatus == ScheduleApprovalStatus.SubmissionPending && row.NextAttemptAtUtc <= utc)
            .OrderBy(row => row.NextAttemptAtUtc).ThenBy(row => row.Id).Select(row => new { row.CompanyId, row.Id }).Take(25).ToArrayAsync(ct))
            .Select(row => (row.CompanyId, row.Id)).ToArray();
    public Task<ScheduleChangeReceipt?> ReceiptAsync(Guid company, Guid eventId, CancellationToken ct) =>
        db.ScheduleChangeReceipts.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == company && row.EventId == eventId, ct);
    public Task<EmployeeScheduleDay?> PublishedForUpdateAsync(Guid company, Guid employee, DateOnly date, CancellationToken ct) =>
        db.PublishedDays.SingleOrDefaultAsync(row => row.CompanyId == company && row.EmployeeId == employee && row.WorkDate == date && row.IsCurrent, ct);
    public void Add(ScheduleChangeApplication application) => db.ScheduleChanges.Add(application);
    public void Add(ScheduleChangeEvent history) => db.ScheduleChangeEvents.Add(history);
    public void Add(ScheduleChangeReceipt receipt) => db.ScheduleChangeReceipts.Add(receipt);
}
