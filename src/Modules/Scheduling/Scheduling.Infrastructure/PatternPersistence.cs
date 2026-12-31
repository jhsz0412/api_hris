using Microsoft.EntityFrameworkCore;
using Scheduling.Domain;

namespace Scheduling.Infrastructure;

public sealed partial class SchedulingDbContext
{
    public DbSet<SchedulePattern> Patterns => Set<SchedulePattern>();

    private static void ConfigurePatterns(ModelBuilder model)
    {
        model.Entity<SchedulePattern>(b =>
        {
            b.ToTable("SchedulePatterns", table => table.HasCheckConstraint("CK_SchedulePatterns_CycleLength",
                "([Kind] = 1 AND [CycleLength] = 7) OR ([Kind] = 2 AND [CycleLength] BETWEEN 1 AND 56)"));
            b.HasAlternateKey(pattern => new { pattern.CompanyId, pattern.Id });
            b.HasIndex(pattern => new { pattern.CompanyId, pattern.PatternId, pattern.Version }).IsUnique();
            b.HasIndex(pattern => new { pattern.CompanyId, pattern.IsCurrent, pattern.Code });
            b.HasOne<SchedulingCompany>().WithMany().HasForeignKey(pattern => pattern.CompanyId).OnDelete(DeleteBehavior.NoAction);
            b.Property(pattern => pattern.Code).HasMaxLength(30);
            b.Property(pattern => pattern.Name).HasMaxLength(100);
            b.Property(pattern => pattern.Description).HasMaxLength(500);
            b.Property(pattern => pattern.IsGenerated).HasDefaultValue(false);
            b.Property(pattern => pattern.RowVersion).IsRowVersion();
            b.HasMany(pattern => pattern.Days).WithOne().HasForeignKey(day => new { day.CompanyId, day.PatternVersionId })
                .HasPrincipalKey(pattern => new { pattern.CompanyId, pattern.Id });
        });
        model.Entity<SchedulePatternDay>(b =>
        {
            b.ToTable("SchedulePatternDays", table =>
            {
                table.HasCheckConstraint("CK_SchedulePatternDays_DayNumber", "[DayNumber] BETWEEN 1 AND 56");
                table.HasCheckConstraint("CK_SchedulePatternDays_Overrides",
                    "([ShiftRevisionId] IS NULL AND [StartTimeOverride] IS NULL AND [EndTimeOverride] IS NULL AND [EndDayOffsetOverride] IS NULL) OR " +
                    "([ShiftRevisionId] IS NOT NULL AND (([StartTimeOverride] IS NULL AND [EndTimeOverride] IS NULL AND [EndDayOffsetOverride] IS NULL) OR " +
                    "([StartTimeOverride] IS NOT NULL AND [EndTimeOverride] IS NOT NULL AND [EndDayOffsetOverride] IN (0, 1))))");
                table.HasCheckConstraint("CK_SchedulePatternDays_Snapshots",
                    "([ShiftRevisionId] IS NULL AND [ShiftCodeSnapshot] IS NULL AND [ShiftNameSnapshot] IS NULL AND [ShiftTypeSnapshot] IS NULL AND [SchedulingModeSnapshot] IS NULL) OR " +
                    "([ShiftRevisionId] IS NOT NULL AND [ShiftCodeSnapshot] IS NOT NULL AND [ShiftNameSnapshot] IS NOT NULL AND [ShiftTypeSnapshot] IS NOT NULL AND [SchedulingModeSnapshot] IS NOT NULL)");
            });
            b.HasKey(day => new { day.CompanyId, day.PatternVersionId, day.DayNumber });
            b.Property(day => day.LineName).HasMaxLength(100);
            b.Property(day => day.Location).HasMaxLength(200);
            b.Property(day => day.ShiftCodeSnapshot).HasMaxLength(30);
            b.Property(day => day.ShiftNameSnapshot).HasMaxLength(100);
            b.HasOne<ShiftDefinition>().WithMany().HasForeignKey(day => new { day.CompanyId, day.ShiftRevisionId })
                .HasPrincipalKey(shift => new { shift.CompanyId, shift.Id }).OnDelete(DeleteBehavior.NoAction);
        });
    }
}

internal sealed partial class SchedulingStore
{
    public Task<SchedulePattern[]> PatternsAsync(Guid companyId, CancellationToken ct) =>
        db.Patterns.AsNoTracking().Where(pattern => pattern.CompanyId == companyId && pattern.IsCurrent && !pattern.IsGenerated)
            .Include(pattern => pattern.Days).OrderBy(pattern => pattern.Code).ToArrayAsync(ct);

    public Task<SchedulePattern?> CurrentPatternAsync(Guid companyId, Guid patternId, bool track, CancellationToken ct) =>
        (track ? db.Patterns.AsTracking() : db.Patterns.AsNoTracking()).Include(pattern => pattern.Days)
            .SingleOrDefaultAsync(pattern => pattern.CompanyId == companyId && pattern.PatternId == patternId && pattern.IsCurrent, ct);

    public Task<ShiftDefinition[]> ShiftRevisionsAsync(Guid companyId, Guid[] ids, CancellationToken ct) =>
        db.Shifts.AsNoTracking().Where(shift => shift.CompanyId == companyId && ids.Contains(shift.Id))
            .Include(shift => shift.Breaks).Include(shift => shift.Segments)
            .Include(shift => shift.NightDifferentialWindows).ToArrayAsync(ct);

    public void Add(SchedulePattern pattern) => db.Patterns.Add(pattern);
}
