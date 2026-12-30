using BuildingBlocks.Infrastructure;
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
    }
}

public sealed class OvertimeStore(OvertimeDbContext db) : IOvertimeStore
{
    public Task<OvertimePolicyRevision[]> PoliciesAsync(Guid company, CancellationToken ct) => db.Policies.AsNoTracking()
        .Where(x => x.CompanyId == company).OrderByDescending(x => x.EffectiveFrom).ToArrayAsync(ct);

    public Task<OvertimePolicyRevision?> PolicyAtAsync(Guid company, DateOnly date, CancellationToken ct) => db.Policies.AsNoTracking()
        .Where(x => x.CompanyId == company && x.EffectiveFrom <= date).OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);

    public void Add(OvertimePolicyRevision revision) => db.Policies.Add(revision);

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
        return services;
    }
}
