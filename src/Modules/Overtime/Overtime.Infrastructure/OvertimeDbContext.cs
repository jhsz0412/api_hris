using BuildingBlocks.Infrastructure;
using Approvals.Application;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Overtime.Application;
using Overtime.Domain;

namespace Overtime.Infrastructure;

public sealed class OvertimeDbContext(DbContextOptions<OvertimeDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<OvertimePolicyRevision> Policies => Set<OvertimePolicyRevision>();
    public DbSet<OvertimeRequest> Requests => Set<OvertimeRequest>();
    public DbSet<OvertimeRequestEvent> RequestEvents => Set<OvertimeRequestEvent>();

    public static void Configure(DbContextOptionsBuilder options, string? connection = null) =>
        options.UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "overtime"));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("overtime");
        model.Entity<AuditEntry>().HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });
        model.Entity<OvertimePolicyRevision>(entity =>
        {
            entity.ToTable("PolicyRevisions");
            entity.HasKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EffectiveFrom }).IsUnique().HasFilter(null);
            entity.Property(x => x.Name).HasMaxLength(120);
        });
        model.Entity<OvertimeRequest>(entity =>
        {
            entity.ToTable("Requests", table => table.HasCheckConstraint("CK_Overtime_RequestInterval", "[StartsAt] < [EndsAt]"));
            entity.HasKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.WorkDate, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.WorkDate, x.State });
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.Property(x => x.Reason).HasMaxLength(2000);
            entity.Property(x => x.ExceptionReason).HasMaxLength(1000);
            entity.Property(x => x.ReviewReason).HasMaxLength(1000);
        });
        model.Entity<OvertimeRequestEvent>(entity =>
        {
            entity.ToTable("RequestEvents");
            entity.HasKey(x => new { x.CompanyId, x.RequestId, x.OperationId });
            entity.HasIndex(x => new { x.CompanyId, x.RequestId, x.Version }).IsUnique();
            entity.HasOne<OvertimeRequest>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.RequestId }).OnDelete(DeleteBehavior.Restrict);
            entity.Property(x => x.Action).HasMaxLength(40);
            entity.Property(x => x.InputFingerprint).HasMaxLength(64);
        });
    }
}

public sealed class OvertimeStore(OvertimeDbContext db) : IOvertimeStore
{
    public Task<OvertimePolicyRevision[]> PoliciesAsync(Guid company, CancellationToken ct) => db.Policies.AsNoTracking()
        .Where(x => x.CompanyId == company).OrderByDescending(x => x.EffectiveFrom).ToArrayAsync(ct);

    public Task<OvertimePolicyRevision?> PolicyAtAsync(Guid company, DateOnly date, CancellationToken ct) => db.Policies.AsNoTracking()
        .Where(x => x.CompanyId == company && x.EffectiveFrom <= date).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);

    public void Add(OvertimePolicyRevision revision) => db.Policies.Add(revision);

    public Task<OvertimeRequest?> RequestAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.Requests : db.Requests.AsNoTracking()).SingleOrDefaultAsync(x => x.CompanyId == company && x.Id == id, ct);

    public Task<OvertimeRequest[]> RequestsAsync(Guid company, Guid[] visible, DateOnly? from, DateOnly? to,
        OvertimeRequestState? state, int offset, CancellationToken ct) => db.Requests.AsNoTracking()
        .Where(x => x.CompanyId == company && visible.Contains(x.EmployeeId) &&
            (from == null || x.WorkDate >= from) && (to == null || x.WorkDate <= to) && (state == null || x.State == state))
        .OrderByDescending(x => x.WorkDate).ThenBy(x => x.Id).Skip(offset).Take(50).ToArrayAsync(ct);

    public Task<OvertimeRequest[]> ConflictsAsync(Guid company, Guid employee, Guid? ignore, DateOnly from, DateOnly to, CancellationToken ct) =>
        db.Requests.AsNoTracking().Where(x => x.CompanyId == company && x.EmployeeId == employee && x.Id != ignore &&
            (x.State == OvertimeRequestState.Submitted || x.State == OvertimeRequestState.UnderApproval || x.State == OvertimeRequestState.Approved) &&
            x.WorkDate >= from && x.WorkDate <= to).ToArrayAsync(ct);

    public Task<OvertimeRequestEvent[]> EventsAsync(Guid company, Guid request, CancellationToken ct) => db.RequestEvents.AsNoTracking()
        .Where(x => x.CompanyId == company && x.RequestId == request).OrderBy(x => x.Version).ToArrayAsync(ct);

    public void Add(OvertimeRequest request) => db.Requests.Add(request);
    public void Add(OvertimeRequestEvent entry) => db.RequestEvents.Add(entry);

    public async Task<T> WriteAsync<T>(Guid company, Func<Task<T>> action, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
        {
            var result = await action();
            await db.SaveChangesAsync(ct);
            return result;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var resource = $"overtime:{company:N}";
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @result < 0 THROW 51005, 'Overtime write lock unavailable.', 1;
                """, ct);
            var result = await action();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 or 51005 })
        {
            throw new InvalidOperationException("Another overtime update is in progress. Retry the operation.", error);
        }
        finally { db.ChangeTracker.Clear(); }
    }
}

public sealed class OvertimeSeeder(OvertimeStore store)
{
    public async Task SeedAsync(IEnumerable<Guid> companyIds, CancellationToken ct = default)
    {
        foreach (var company in companyIds.Distinct())
            await store.WriteAsync(company, async () =>
            {
                if ((await store.PoliciesAsync(company, ct)).Length == 0)
                    store.Add(OvertimePolicyRevision.Starter(company));
                return true;
            }, ct);
    }
}

public static class OvertimeRegistration
{
    public static IServiceCollection AddOvertime(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<OvertimeDbContext>(options =>
            OvertimeDbContext.Configure(options, configuration.GetConnectionString("HrisSys")));
        services.AddScoped<IOvertimeStore, OvertimeStore>();
        services.AddScoped<OvertimePolicyService>();
        services.AddScoped<OvertimeFilingValidator>();
        services.AddScoped<OvertimeRequestService>();
        services.AddScoped<OvertimeApprovalAttempt>();
        services.AddScoped<OvertimeApprovalProcessor>();
        services.AddScoped<IApprovalSubmissionSource, OvertimeApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, OvertimeApprovalOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, OvertimeApprovalRegistration>();
        services.AddHostedService<OvertimeApprovalRecovery>();
        return services;
    }
}
