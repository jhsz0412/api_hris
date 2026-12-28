using Microsoft.EntityFrameworkCore;
using Scheduling.Domain;

namespace Scheduling.Infrastructure;

public sealed partial class SchedulingDbContext
{
    public DbSet<SchedulingHoliday> Holidays => Set<SchedulingHoliday>();
    public DbSet<SchedulingWorkweek> Workweeks => Set<SchedulingWorkweek>();

    private static void ConfigureCompanyCalendar(ModelBuilder model)
    {
        model.Entity<SchedulingHoliday>(b =>
        {
            b.ToTable("CompanyHolidays");
            b.HasIndex(row => new { row.CompanyId, row.Date }).IsUnique();
            b.HasOne<SchedulingCompany>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.NoAction);
            b.Property(row => row.Name).HasMaxLength(100);
            b.Property(row => row.RowVersion).IsRowVersion();
        });
        model.Entity<SchedulingWorkweek>(b =>
        {
            b.ToTable("CompanyWorkweeks", table => table.HasCheckConstraint("CK_SchedulingWorkweek_Days",
                "[Monday] = 1 OR [Tuesday] = 1 OR [Wednesday] = 1 OR [Thursday] = 1 OR [Friday] = 1 OR [Saturday] = 1 OR [Sunday] = 1"));
            b.HasKey(row => row.CompanyId);
            b.HasOne<SchedulingCompany>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.NoAction);
            b.Ignore(row => row.Days);
            b.Property(row => row.RowVersion).IsRowVersion();
        });
    }
}

internal sealed partial class SchedulingStore
{
    public Task<SchedulingWorkweek?> WorkweekAsync(Guid company, bool track, CancellationToken ct) =>
        (track ? db.Workweeks.AsTracking() : db.Workweeks.AsNoTracking()).SingleOrDefaultAsync(row => row.CompanyId == company, ct);
    public Task<SchedulingHoliday[]> HolidaysAsync(Guid company, DateOnly? from, DateOnly? to, CancellationToken ct) =>
        db.Holidays.AsNoTracking().Where(row => row.CompanyId == company && (from == null || from <= row.Date) &&
            (to == null || row.Date <= to)).OrderBy(row => row.Date).ToArrayAsync(ct);
    public Task<SchedulingHoliday?> HolidayAsync(Guid company, Guid id, CancellationToken ct) =>
        db.Holidays.SingleOrDefaultAsync(row => row.CompanyId == company && row.Id == id, ct);
    public Task<DateOnly?> FirstScheduledDateAsync(Guid company, Guid employee, CancellationToken ct) =>
        db.EmployeeAssignments.Where(row => row.CompanyId == company && row.EmployeeId == employee)
            .Select(row => row.FirstEffectiveFrom).MinAsync(ct);
    public void Add(SchedulingWorkweek week) => db.Workweeks.Add(week);
    public void Add(SchedulingHoliday holiday) => db.Holidays.Add(holiday);
    public void Remove(SchedulingHoliday holiday) => db.Holidays.Remove(holiday);
}
