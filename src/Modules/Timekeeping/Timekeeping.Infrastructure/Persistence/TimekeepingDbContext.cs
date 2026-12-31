using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;
using Timekeeping.Domain;

namespace Timekeeping.Infrastructure.Persistence;

public sealed partial class TimekeepingDbContext(
    DbContextOptions<TimekeepingDbContext> options,
    IHttpContextAccessor? http = null,
    ICompanyContext? context = null) : AuditedDbContext(options, http)
{
    public DbSet<RawAttendanceTransaction> RawAttendanceTransactions => Set<RawAttendanceTransaction>();
    internal DbSet<TimekeepingEmployeeReference> Employees => Set<TimekeepingEmployeeReference>();

    private bool setupScope;
    internal bool IsSetup => (context is null || setupScope) && http?.HttpContext is null;

    public IDisposable BeginSetupScope()
    {
        if (http?.HttpContext is not null)
            throw new UnauthorizedAccessException("Setup bypass is unavailable during requests.");
        var previous = setupScope;
        setupScope = true;
        return new SetupScope(() => setupScope = previous);
    }

    private sealed class SetupScope(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    private Guid[] ReadCompanyIds => context?.ReadCompanyIds
        .Where(context.CanReadCompany).Distinct().ToArray() ?? [];

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("Timekeeping");
        ConfigureRawAttendance(model);
        ConfigureAttendanceApplications(model);
        model.Entity<TimekeepingCompanyReference>(b =>
        {
            b.ToTable("Companies", "Organization", table => table.ExcludeFromMigrations());
            b.HasKey(x => x.Id);
        });
        model.Entity<TimekeepingEmployeeReference>(b =>
        {
            b.ToTable("Employees", "Organization", table => table.ExcludeFromMigrations());
            b.HasKey(x => new { x.CompanyId, x.Id });
            b.Property(x => x.EmployeeNumber).HasMaxLength(50);
            b.Property(x => x.FirstName).HasMaxLength(100);
            b.Property(x => x.MiddleName).HasMaxLength(100);
            b.Property(x => x.LastName).HasMaxLength(100);
            b.Property(x => x.NameSuffix).HasMaxLength(20);
            b.Property(x => x.BiometricsId).HasMaxLength(50);
        });
    }

    private void ConfigureRawAttendance(ModelBuilder model)
    {
        model.Entity<RawAttendanceTransaction>(b =>
        {
            b.ToTable("time_in_out");
            b.HasKey(x => new { x.CompanyId, x.SourceSystem, x.SourceInstance, x.SourceTransactionId });
            b.Property(x => x.CompanyId).HasColumnName("company_id");
            b.Property(x => x.SourceRecordId).HasColumnName("id");
            b.Property(x => x.EmpCode).HasColumnName("emp_code").HasMaxLength(50);
            b.Property(x => x.PunchTime).HasColumnName("punch_time");
            b.Property(x => x.PunchState).HasColumnName("punch_state").HasMaxLength(20);
            b.Property(x => x.VerifyType).HasColumnName("verify_type").HasMaxLength(20);
            b.Property(x => x.WorkCode).HasColumnName("work_code").HasMaxLength(50);
            b.Property(x => x.TerminalSn).HasColumnName("terminal_sn").HasMaxLength(100);
            b.Property(x => x.TerminalAlias).HasColumnName("terminal_alias").HasMaxLength(100);
            b.Property(x => x.AreaAlias).HasColumnName("area_alias").HasMaxLength(100);
            b.Property(x => x.UploadTime).HasColumnName("upload_time");
            b.Property(x => x.SourceSystem).HasColumnName("source_system").HasMaxLength(50);
            b.Property(x => x.SourceInstance).HasColumnName("source_instance").HasMaxLength(100);
            b.Property(x => x.SourceTransactionId).HasColumnName("source_transaction_id").HasMaxLength(100);
            b.Property(x => x.SourceTimeZoneId).HasColumnName("source_time_zone_id").HasMaxLength(100);
            b.Property(x => x.PunchTimeUtc).HasColumnName("punch_time_utc");
            b.Property(x => x.ImportedAtUtc).HasColumnName("imported_at_utc");
            b.Property(x => x.EmployeeId).HasColumnName("employee_id");
            b.HasOne<TimekeepingCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne<TimekeepingEmployeeReference>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.EmployeeId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id })
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.CompanyId, x.EmpCode, x.PunchTime });
            b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.PunchTimeUtc });
            b.HasIndex(x => new { x.CompanyId, x.PunchTime });
            b.HasQueryFilter(x => IsSetup || ReadCompanyIds.Contains(x.CompanyId));
        });
    }

    private void GuardWrites()
    {
        if (ChangeTracker.Entries().Any(entry => entry.Entity is AttendanceApplicationEvent or AttendanceApprovalReceipt or AttendanceAuthorization &&
            entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Attendance application history is append-only.");
        foreach (var entry in ChangeTracker.Entries<RawAttendanceTransaction>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Raw attendance transactions are immutable.");
            if (entry.State != EntityState.Added) continue;
            entry.Entity.Validate();
            if (!IsSetup && (context is null || context.CompanyId != entry.Entity.CompanyId ||
                !context.CanWriteCompany(entry.Entity.CompanyId)))
                throw new UnauthorizedAccessException("Company write access denied.");
        }
    }

    public override int SaveChanges() => SaveChanges(true);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default) => SaveChangesAsync(true, ct);

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        GuardWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }
}

internal sealed class TimekeepingCompanyReference
{
    public Guid Id { get; set; }
}

internal sealed class TimekeepingEmployeeReference
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public string EmployeeNumber { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = string.Empty;
    public string? NameSuffix { get; set; }
    public string? BiometricsId { get; set; }
}
