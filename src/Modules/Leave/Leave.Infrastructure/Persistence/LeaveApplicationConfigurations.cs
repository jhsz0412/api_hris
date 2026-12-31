using Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveApplicationConfigurations : IEntityTypeConfiguration<LeaveApplication>,
    IEntityTypeConfiguration<LeaveApplicationDay>, IEntityTypeConfiguration<LeaveAttachment>,
    IEntityTypeConfiguration<LeaveAttachmentContent>, IEntityTypeConfiguration<LeaveApplicationEvent>
{
    public void Configure(EntityTypeBuilder<LeaveApplication> b)
    {
        b.ToTable("LeaveApplications", t => t.HasCheckConstraint("CK_LeaveApplications_DatesAndDays",
            "[StartDate] <= [EndDate] AND [TotalDays] > 0"));
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasCompany();
        b.HasOne<LeaveApplication>().WithMany().HasForeignKey(x => new { x.CompanyId, x.OriginalApplicationId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasEmployment(nameof(LeaveApplication.EmployeeId));
        b.HasOne<LeavePeriod>().WithMany().HasForeignKey(x => new { x.CompanyId, x.LeaveTypeId, x.LeavePeriodId })
            .HasPrincipalKey(x => new { x.CompanyId, x.LeaveTypeId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasMany(x => x.Days).WithOne().HasForeignKey(x => new { x.CompanyId, x.ApplicationId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.Reason).HasMaxLength(1000);
        b.Property(x => x.SubmissionError).HasMaxLength(500);
        b.Property(x => x.TotalDays).HasPrecision(6, 2);
        b.Property(x => x.SubmittedPolicyName).HasMaxLength(100);
        b.Property(x => x.SubmittedPolicyVersion).HasMaxLength(8);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Status, x.StartDate, x.EndDate });
        b.HasIndex(x => new { x.CompanyId, x.AuthorUserId, x.CreatedAtUtc });
    }

    public void Configure(EntityTypeBuilder<LeaveApplicationDay> b)
    {
        b.ToTable("LeaveApplicationDays", t => t.HasCheckConstraint("CK_LeaveApplicationDays_Portion",
            "([Portion] IN (1, 3, 4) AND [HourlyDays] IS NULL) OR " +
            "([Portion] = 5 AND [HourlyDays] IS NOT NULL AND [HourlyDays] > 0 AND [HourlyDays] <= 1 AND " +
            "[CoveredMinutes] IS NOT NULL AND [CoveredMinutes] > 0 AND [StartsAtLocal] IS NOT NULL AND " +
            "[EndsAtLocal] IS NOT NULL AND [StartsAtLocal] < [EndsAtLocal])"));
        b.HasKey(x => new { x.CompanyId, x.ApplicationId, x.Date });
        b.Ignore(x => x.Days);
        b.Property(x => x.HourlyDays).HasPrecision(3, 2);
        b.Property(x => x.CalendarRevision).HasMaxLength(180);
        b.Property(x => x.CalendarTimeZoneId).HasMaxLength(128);
    }

    public void Configure(EntityTypeBuilder<LeaveAttachment> b)
    {
        b.ToTable("LeaveAttachments");
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<LeaveApplication>().WithMany().HasForeignKey(x => new { x.CompanyId, x.ApplicationId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.FileName).HasMaxLength(255);
        b.Property(x => x.ContentType).HasMaxLength(100);
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.HasOne(x => x.Content).WithOne().HasForeignKey<LeaveAttachmentContent>(x => new { x.CompanyId, x.AttachmentId })
            .HasPrincipalKey<LeaveAttachment>(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<LeaveAttachmentContent> b)
    {
        b.ToTable("LeaveAttachmentContents");
        b.HasKey(x => new { x.CompanyId, x.AttachmentId });
    }

    public void Configure(EntityTypeBuilder<LeaveApplicationEvent> b)
    {
        b.ToTable("LeaveApplicationEvents");
        b.HasKey(x => new { x.CompanyId, x.ApplicationId, x.Sequence });
        b.HasOne<LeaveApplication>().WithMany().HasForeignKey(x => new { x.CompanyId, x.ApplicationId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.OccurredAtUtc).IsUtc();
    }
}
