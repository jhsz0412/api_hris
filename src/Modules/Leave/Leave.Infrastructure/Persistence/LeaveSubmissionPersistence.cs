using Leave.Application;
using Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveSubmissionConfigurations : IEntityTypeConfiguration<LeaveSubmissionIntent>,
    IEntityTypeConfiguration<LeaveApprovalReceipt>
{
    public void Configure(EntityTypeBuilder<LeaveSubmissionIntent> b)
    {
        b.ToTable("LeaveSubmissionIntents");
        b.HasKey(x => new { x.CompanyId, x.Key });
        b.HasCompany();
        b.HasEmployment(nameof(LeaveSubmissionIntent.EmployeeId));
        b.Property(x => x.ReservedDays).HasPrecision(6, 2);
        b.Property(x => x.SubmittedAtUtc).IsUtc();
        b.Property(x => x.FinishedAtUtc).IsUtc();
        b.Property(x => x.NextAttemptAtUtc).IsUtc();
        b.Property(x => x.Error).HasMaxLength(500);
        b.HasIndex(x => new { x.CompanyId, x.RequestId }).IsUnique().HasFilter("[RequestId] IS NOT NULL");
        b.HasIndex(x => new { x.CompanyId, x.ApplicationId });
        b.HasIndex(x => new { x.NextAttemptAtUtc, x.Key }).HasFilter("[FinishedAtUtc] IS NULL AND [RequestId] IS NULL");
    }

    public void Configure(EntityTypeBuilder<LeaveApprovalReceipt> b)
    {
        b.ToTable("LeaveApprovalReceipts");
        b.HasKey(x => new { x.CompanyId, x.EventId });
        b.Property(x => x.OccurredAtUtc).IsUtc();
        b.HasOne<LeaveSubmissionIntent>().WithMany().HasForeignKey(x => new { x.CompanyId, x.SubmissionKey })
            .OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class LeaveSubmissionStore(LeaveDbContext db) : ILeaveSubmissionStore
{
    public Task<LeaveSubmissionIntent?> FindAsync(Guid companyId, Guid key, bool track, CancellationToken ct)
    {
        IQueryable<LeaveSubmissionIntent> query = db.SubmissionIntents;
        if (!track) query = query.AsNoTracking();
        return query.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Key == key, ct);
    }

    public Task<LeaveSubmissionIntent?> FindActiveAsync(Guid companyId, Guid applicationId, CancellationToken ct) =>
        (from app in db.Applications.AsNoTracking()
         join intent in db.SubmissionIntents.AsNoTracking() on new { app.CompanyId, app.Id, Key = app.SubmissionKey }
             equals new { intent.CompanyId, Id = intent.ApplicationId, Key = (Guid?)intent.Key }
         where app.CompanyId == companyId && app.Id == applicationId
         select intent).SingleOrDefaultAsync(ct);

    public Task<bool> HasReceiptAsync(Guid companyId, Guid eventId, CancellationToken ct) =>
        db.ApprovalReceipts.AnyAsync(x => x.CompanyId == companyId && x.EventId == eventId, ct);

    public void Add(LeaveSubmissionIntent intent) => db.SubmissionIntents.Add(intent);
    public void Add(LeaveApprovalReceipt receipt) => db.ApprovalReceipts.Add(receipt);
}
