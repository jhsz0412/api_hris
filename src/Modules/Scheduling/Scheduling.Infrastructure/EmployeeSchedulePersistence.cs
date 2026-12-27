using Microsoft.EntityFrameworkCore;
using Scheduling.Domain;

namespace Scheduling.Infrastructure;

public sealed partial class SchedulingDbContext
{
    public DbSet<EmployeeScheduleAssignment> EmployeeAssignments => Set<EmployeeScheduleAssignment>();
    public DbSet<EmployeeScheduleDay> PublishedDays => Set<EmployeeScheduleDay>();

    private static void ConfigureEmployeeSchedules(ModelBuilder model)
    {
        model.Entity<SchedulingEmployment>(b =>
        {
            b.ToTable("Employees", "Organization", table => table.ExcludeFromMigrations());
            b.HasKey(employee => new { employee.CompanyId, employee.Id });
        });
        model.Entity<EmployeeScheduleAssignment>(b =>
        {
            b.ToTable("EmployeeScheduleAssignments", table => table.HasCheckConstraint("CK_EmployeeScheduleAssignments_Range",
                "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]"));
            b.HasIndex(row => new { row.CompanyId, row.EmployeeId, row.EffectiveFrom });
            b.HasOne<SchedulingEmployment>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.EmployeeId }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<SchedulePattern>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.PatternVersionId })
                .HasPrincipalKey(pattern => new { pattern.CompanyId, pattern.Id }).OnDelete(DeleteBehavior.NoAction);
            b.Property(row => row.RowVersion).IsRowVersion();
        });
        model.Entity<EmployeeScheduleDay>(b =>
        {
            b.ToTable("EmployeeScheduleDays", table => table.HasCheckConstraint("CK_EmployeeScheduleDays_Interval",
                "([StartsAt] IS NULL AND [EndsAt] IS NULL AND [ExpectedMinutes] = 0 AND [ShiftRevisionId] IS NULL) OR " +
                "([StartsAt] IS NOT NULL AND [EndsAt] IS NOT NULL AND [EndsAt] > [StartsAt] AND [ExpectedMinutes] >= 0 AND [ShiftRevisionId] IS NOT NULL)"));
            b.HasIndex(row => new { row.CompanyId, row.EmployeeId, row.WorkDate, row.Revision }).IsUnique();
            b.HasIndex(row => new { row.CompanyId, row.EmployeeId, row.IsCurrent, row.WorkDate });
            b.HasOne<SchedulingEmployment>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.EmployeeId }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<SchedulePattern>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.PatternVersionId })
                .HasPrincipalKey(pattern => new { pattern.CompanyId, pattern.Id }).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ShiftDefinition>().WithMany().HasForeignKey(row => new { row.CompanyId, row.ShiftRevisionId })
                .HasPrincipalKey(shift => new { shift.CompanyId, shift.Id }).OnDelete(DeleteBehavior.NoAction);
            b.Ignore(row => row.Status);
            b.Property(row => row.TimeZoneId).HasMaxLength(128);
            b.Property(row => row.ShiftName).HasMaxLength(100);
        });
    }
}

internal sealed class SchedulingEmployment
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
}

internal sealed partial class SchedulingStore
{
    public Task<SchedulePattern[]> PatternRevisionsAsync(Guid companyId, Guid[] ids, CancellationToken ct) =>
        db.Patterns.AsNoTracking().Where(row => row.CompanyId == companyId && ids.Contains(row.Id)).Include(row => row.Days).ToArrayAsync(ct);

    public Task<EmployeeScheduleAssignment[]> AssignmentsAsync(Guid companyId, Guid[] employees, DateOnly? from, DateOnly? to, CancellationToken ct) =>
        db.EmployeeAssignments.AsNoTracking().Where(row => row.CompanyId == companyId && employees.Contains(row.EmployeeId) &&
            (from == null || row.EffectiveTo == null || row.EffectiveTo >= from) && (to == null || row.EffectiveFrom <= to))
            .OrderBy(row => row.EffectiveFrom).ToArrayAsync(ct);

    public Task<EmployeeScheduleAssignment?> AssignmentAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.EmployeeAssignments.SingleOrDefaultAsync(row => row.CompanyId == companyId && row.Id == id, ct);

    public void Add(EmployeeScheduleAssignment assignment) => db.EmployeeAssignments.Add(assignment);

    public Task<EmployeeScheduleDay[]> PublishedAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to, CancellationToken ct) =>
        db.PublishedDays.AsNoTracking().Where(row => row.CompanyId == companyId && row.IsCurrent &&
            employees.Contains(row.EmployeeId) && row.WorkDate >= from && row.WorkDate <= to).ToArrayAsync(ct);

    public void Add(EmployeeScheduleDay day) => db.PublishedDays.Add(day);
}
