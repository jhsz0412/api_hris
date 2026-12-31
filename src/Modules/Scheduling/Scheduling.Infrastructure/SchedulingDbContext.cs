using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Scheduling.Domain;

namespace Scheduling.Infrastructure;

public sealed partial class SchedulingDbContext(DbContextOptions<SchedulingDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<ShiftDefinition> Shifts => Set<ShiftDefinition>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("Scheduling");
        ConfigurePatterns(model);
        ConfigureEmployeeSchedules(model);
        ConfigureCompanyCalendar(model);
        ConfigureScheduleChanges(model);
        model.Entity<SchedulingCompany>().ToTable("Companies", "Organization", table => table.ExcludeFromMigrations());
        model.Entity<ShiftDefinition>(b =>
        {
            b.ToTable("ShiftDefinitions", table =>
            {
                table.HasCheckConstraint("CK_ShiftDefinitions_Duration",
                    "[EndDayOffset] IN (0, 1) AND DATEDIFF(minute, [StartTime], [EndTime]) + [EndDayOffset] * 1440 BETWEEN 1 AND 1439");
                table.HasCheckConstraint("CK_ShiftDefinitions_Scheduling",
                    "[SchedulingMode] IN (1, 2, 3) AND [GracePeriodMinutes] BETWEEN 0 AND 240 AND [PreCaptureMinutes] BETWEEN 0 AND 720 AND [PostCaptureMinutes] BETWEEN 0 AND 720 AND [BreakRule] IN (1, 2) AND ([RequiredNetMinutes] IS NULL OR [RequiredNetMinutes] BETWEEN 1 AND 1440)");
                table.HasCheckConstraint("CK_ShiftDefinitions_FlexibleHours",
                    "([CoreStart] IS NULL AND [CoreEnd] IS NULL) OR ([CoreStart] IS NOT NULL AND [CoreEnd] IS NOT NULL AND " +
                    "DATEDIFF(minute, [CoreStart], [CoreEnd]) + ([CoreEndDayOffset] - [CoreStartDayOffset]) * 1440 > 0)");
                table.HasCheckConstraint("CK_ShiftDefinitions_FlexibleOffsets",
                    "[LatestTimeInDayOffset] IN (0, 1) AND [LatestTimeOutDayOffset] IN (0, 1) AND " +
                    "[CoreStartDayOffset] IN (0, 1) AND [CoreEndDayOffset] IN (0, 1)");
                table.HasCheckConstraint("CK_ShiftDefinitions_Overtime",
                    "([OvertimeMaximumApplicationMinutes] IS NULL OR [OvertimeMaximumApplicationMinutes] BETWEEN 0 AND 1440) AND ([OvertimeMaximumUnpaidBreakMinutes] IS NULL OR [OvertimeMaximumUnpaidBreakMinutes] BETWEEN 0 AND 1439) AND ([OvertimeMaximumDailyMinutes] IS NULL OR [OvertimeMaximumDailyMinutes] BETWEEN 0 AND 1440) AND ([OvertimeMinimumDailyMinutes] IS NULL OR [OvertimeMinimumDailyMinutes] BETWEEN 0 AND 1440) AND ([OvertimeMinimumApplicationMinutes] IS NULL OR [OvertimeMinimumApplicationMinutes] BETWEEN 0 AND 1440) AND ([OvertimeAutoBreakThresholdMinutes] IS NULL OR [OvertimeAutoBreakThresholdMinutes] BETWEEN 0 AND 1440) AND ([OvertimeAutoBreakDeductionMinutes] IS NULL OR [OvertimeAutoBreakDeductionMinutes] BETWEEN 0 AND 1440)");
            });
            b.HasAlternateKey(x => new { x.CompanyId, x.Id });
            b.HasIndex(x => new { x.CompanyId, x.ShiftId, x.Version }).IsUnique();
            b.HasIndex(x => new { x.CompanyId, x.IsCurrent, x.Code });
            b.HasOne<SchedulingCompany>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.Code).HasMaxLength(30);
            b.Property(x => x.Name).HasMaxLength(100);
            b.Property(x => x.Description).HasMaxLength(500);
            b.Property(x => x.SchedulingMode).HasDefaultValue(SchedulingMode.Fixed);
            b.Property(x => x.BreakRule).HasDefaultValue(FlexibleBreakRule.Fixed);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.Ignore(x => x.DurationMinutes);
            b.Ignore(x => x.GrossMinutes);
            b.Ignore(x => x.BreakMinutes);
            b.Ignore(x => x.UnpaidBreakMinutes);
            b.Ignore(x => x.ExpectedMinutes);
            b.HasMany(x => x.Breaks).WithOne().HasForeignKey(x => new { x.CompanyId, x.ShiftDefinitionId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id });
            b.HasMany(x => x.Segments).WithOne().HasForeignKey(x => new { x.CompanyId, x.ShiftDefinitionId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id });
            b.HasMany(x => x.NightDifferentialWindows).WithOne().HasForeignKey(x => new { x.CompanyId, x.ShiftDefinitionId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id });
        });
        model.Entity<ShiftBreak>(b =>
        {
            b.ToTable("ShiftBreaks", table => table.HasCheckConstraint("CK_ShiftBreaks_Interval", "[StartMinute] >= 0 AND [EndMinute] > [StartMinute]"));
            b.HasKey(x => new { x.CompanyId, x.ShiftDefinitionId, x.StartMinute });
        });
        model.Entity<ShiftSegment>(b =>
        {
            b.ToTable("ShiftSegments", table => table.HasCheckConstraint("CK_ShiftSegments_Interval",
                "[StartMinute] >= 0 AND [EndMinute] > [StartMinute] AND [EndMinute] <= 2880"));
            b.HasKey(x => new { x.CompanyId, x.ShiftDefinitionId, x.StartMinute });
        });
        model.Entity<ShiftNightDifferentialWindow>(b =>
        {
            b.ToTable("ShiftNightDifferentialWindows", table => table.HasCheckConstraint(
                "CK_ShiftNightDifferentialWindows_KindOffsets",
                "[Kind] IN (1, 2) AND [StartDayOffset] BETWEEN 0 AND 2 AND [EndDayOffset] BETWEEN 0 AND 2"));
            b.HasKey(x => new { x.CompanyId, x.ShiftDefinitionId, x.Kind });
        });
    }
}

internal sealed class SchedulingCompany { public Guid Id { get; set; } }
