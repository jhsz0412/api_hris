using Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeavePeriodConfiguration : IEntityTypeConfiguration<LeavePeriod>
{
    public void Configure(EntityTypeBuilder<LeavePeriod> b)
    {
        b.ToTable("LeavePeriods", t => t.HasCheckConstraint("CK_LeavePeriods_Dates", "[StartDate] <= [EndDate]"));
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.LeaveTypeId, x.Id });
        b.HasCompany();
        b.HasOne<LeaveType>().WithMany()
            .HasForeignKey(x => new { x.CompanyId, x.LeaveTypeId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.LeaveTypeId, x.StartDate });
    }
}

internal sealed class LeaveAccountConfiguration : IEntityTypeConfiguration<LeaveAccount>
{
    public void Configure(EntityTypeBuilder<LeaveAccount> b)
    {
        b.ToTable("LeaveAccounts", t => t.HasCheckConstraint("CK_LeaveAccounts_Amounts",
            "[GrantedDays] >= 0 AND [ReservedDays] >= 0 AND [ConsumedDays] >= 0 AND " +
            "([GrantedDays] + [AdjustedDays] - [ReservedDays] - [ConsumedDays]) >= 0"));
        b.HasKey(x => new { x.CompanyId, x.EmployeeId, x.LeaveTypeId, x.LeavePeriodId });
        b.HasCompany();
        b.HasEmployment(nameof(LeaveAccount.EmployeeId));
        b.HasOne<LeavePeriod>().WithMany()
            .HasForeignKey(x => new { x.CompanyId, x.LeaveTypeId, x.LeavePeriodId })
            .HasPrincipalKey(x => new { x.CompanyId, x.LeaveTypeId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.GrantedDays).HasPrecision(9, 2);
        b.Property(x => x.AdjustedDays).HasPrecision(9, 2);
        b.Property(x => x.ReservedDays).HasPrecision(9, 2);
        b.Property(x => x.ConsumedDays).HasPrecision(9, 2);
        b.Ignore(x => x.AvailableDays);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId });
        b.HasIndex(x => new { x.CompanyId, x.LeavePeriodId });
    }
}

internal sealed class LeaveLedgerEntryConfiguration : IEntityTypeConfiguration<LeaveLedgerEntry>
{
    public void Configure(EntityTypeBuilder<LeaveLedgerEntry> b)
    {
        b.ToTable("LeaveLedgerEntries", t => t.HasCheckConstraint("CK_LeaveLedgerEntries_Delta",
            "[GrantedDelta] <> 0 OR [AdjustedDelta] <> 0 OR [ReservedDelta] <> 0 OR [ConsumedDelta] <> 0 OR ([EntryType] = 'OvertimeReconciliation' AND [OvertimeSourceId] IS NOT NULL)"));
        b.HasKey(x => x.Id);
        b.HasCompany();
        b.HasOne<LeaveAccount>().WithMany()
            .HasForeignKey(x => new { x.CompanyId, x.EmployeeId, x.LeaveTypeId, x.LeavePeriodId })
            .HasPrincipalKey(x => new { x.CompanyId, x.EmployeeId, x.LeaveTypeId, x.LeavePeriodId })
            .OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.EntryType).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.GrantedDelta).HasPrecision(9, 2);
        b.Property(x => x.AdjustedDelta).HasPrecision(9, 2);
        b.Property(x => x.ReservedDelta).HasPrecision(9, 2);
        b.Property(x => x.ConsumedDelta).HasPrecision(9, 2);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.IdempotencyKey).HasMaxLength(100);
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.IdempotencyKey }).IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.LeaveTypeId, x.LeavePeriodId, x.CreatedAtUtc });
        b.HasIndex(x => new { x.CompanyId, x.OvertimeSourceId, x.EntryType }).HasFilter("[OvertimeSourceId] IS NOT NULL");
    }
}
