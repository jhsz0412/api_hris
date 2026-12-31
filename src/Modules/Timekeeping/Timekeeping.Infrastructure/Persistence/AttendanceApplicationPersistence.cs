using Microsoft.EntityFrameworkCore;
using Timekeeping.Domain;

namespace Timekeeping.Infrastructure.Persistence;

public sealed partial class TimekeepingDbContext
{
    public DbSet<AttendanceApplication> AttendanceApplications => Set<AttendanceApplication>();
    public DbSet<AttendanceApplicationEvent> AttendanceApplicationEvents => Set<AttendanceApplicationEvent>();
    public DbSet<AttendanceApprovalReceipt> AttendanceApprovalReceipts => Set<AttendanceApprovalReceipt>();
    public DbSet<AttendanceAuthorization> AttendanceAuthorizations => Set<AttendanceAuthorization>();

    private static void ConfigureAttendanceApplications(ModelBuilder model)
    {
        model.Entity<AttendanceApplication>(row =>
        {
            row.ToTable("AttendanceApplications", table => table.HasCheckConstraint("CK_AttendanceApplications_DateRange",
                "[From] <= [To]"));
            row.HasKey(app => new { app.CompanyId, app.Id });
            row.HasIndex(app => new { app.CompanyId, app.EmployeeId, app.From, app.To });
            row.HasIndex(app => new { app.Status, app.RetryAtUtc });
            row.HasOne<TimekeepingEmployeeReference>().WithMany()
                .HasForeignKey(app => new { app.CompanyId, Id = app.EmployeeId }).OnDelete(DeleteBehavior.NoAction);
            row.Property(app => app.Reason).HasMaxLength(1000);
            row.Property(app => app.Remarks).HasMaxLength(500);
            row.Property(app => app.RoutingError).HasMaxLength(500);
            row.Property(app => app.Version).IsConcurrencyToken();
            row.Ignore(app => app.Number);
            row.Ignore(app => app.IsEditable);
        });
        model.Entity<AttendanceApplicationEvent>(row =>
        {
            row.ToTable("AttendanceApplicationEvents");
            row.HasKey(item => new { item.CompanyId, item.ApplicationId, item.Version });
            row.Property(item => item.Action).HasMaxLength(60);
            row.Property(item => item.Notes).HasMaxLength(500);
            row.HasOne<AttendanceApplication>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, Id = item.ApplicationId }).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<AttendanceApprovalReceipt>(row =>
        {
            row.ToTable("AttendanceApprovalReceipts");
            row.HasKey(item => new { item.CompanyId, item.EventId });
            row.HasOne<AttendanceApplication>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, Id = item.ApplicationId }).OnDelete(DeleteBehavior.NoAction);
        });
        model.Entity<AttendanceAuthorization>(row =>
        {
            row.ToTable("AttendanceAuthorizations");
            row.HasKey(item => new { item.CompanyId, item.ApplicationId });
            row.HasIndex(item => new { item.CompanyId, item.EmployeeId, item.From });
            row.HasOne<AttendanceApplication>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, Id = item.ApplicationId }).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
