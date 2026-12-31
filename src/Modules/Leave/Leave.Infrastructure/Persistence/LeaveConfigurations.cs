using Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveTypeConfiguration : IEntityTypeConfiguration<LeaveType>,
    IEntityTypeConfiguration<LeaveTypeEligibility>
{
    public void Configure(EntityTypeBuilder<LeaveType> b)
    {
        b.ToTable("LeaveTypes", t =>
        {
            t.HasCheckConstraint("CK_LeaveTypes_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0");
            t.HasCheckConstraint("CK_LeaveTypes_Notice", "[MinimumNoticeDays] >= 0 AND [MinimumNoticeDays] <= 365");
            t.HasCheckConstraint("CK_LeaveTypes_MaxDays",
                "[MaximumDaysPerRequest] IS NULL OR ([MaximumDaysPerRequest] > 0 AND [MaximumDaysPerRequest] <= 366)");
        });
        b.HasKey(x => x.Id);
        b.HasCompany();
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.NormalizedCode).HasMaxLength(30);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.MaximumDaysPerRequest).HasPrecision(6, 2);
        b.Property(x => x.AnnualEntitlementDays).HasPrecision(6, 2);
        b.Property(x => x.MaximumCarryoverDays).HasPrecision(6, 2);
        b.Property(x => x.JobClassification).HasMaxLength(60);
        b.Property(x => x.AllowFullDay).HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.AllowHalfDay).HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedCode }).IsUnique();
        b.HasMany(x => x.EmploymentTypeEligibilities).WithOne()
            .HasForeignKey(x => new { x.CompanyId, x.LeaveTypeId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }

    public void Configure(EntityTypeBuilder<LeaveTypeEligibility> b)
    {
        b.ToTable("LeaveTypeEligibility");
        b.HasKey(x => new { x.CompanyId, x.LeaveTypeId, x.EmploymentTypeId });
        b.HasCompany();
        b.HasEmploymentType(nameof(LeaveTypeEligibility.EmploymentTypeId));
    }
}

internal sealed class CompanyWorkweekConfiguration : IEntityTypeConfiguration<CompanyWorkweek>
{
    public void Configure(EntityTypeBuilder<CompanyWorkweek> b)
    {
        b.ToTable("CompanyWorkweeks", t => t.HasCheckConstraint("CK_CompanyWorkweeks_Days",
            "[Monday] = 1 OR [Tuesday] = 1 OR [Wednesday] = 1 OR [Thursday] = 1 OR " +
            "[Friday] = 1 OR [Saturday] = 1 OR [Sunday] = 1"));
        b.HasKey(x => x.CompanyId);
        b.HasCompany();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
    }
}

internal sealed class LeaveHolidayConfiguration : IEntityTypeConfiguration<LeaveHoliday>
{
    public void Configure(EntityTypeBuilder<LeaveHoliday> b)
    {
        b.ToTable("LeaveHolidays", t => t.HasCheckConstraint("CK_LeaveHolidays_Name", "LEN([Name]) > 0"));
        b.HasKey(x => x.Id);
        b.HasCompany();
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.Date }).IsUnique();
    }
}
