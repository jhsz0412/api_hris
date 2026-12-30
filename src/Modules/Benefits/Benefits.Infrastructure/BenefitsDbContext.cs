using Benefits.Application;
using Benefits.Domain;
using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Benefits.Infrastructure;

public sealed class BenefitsDbContext(DbContextOptions<BenefitsDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<BenefitCategory> Categories => Set<BenefitCategory>();
    public DbSet<BenefitType> Types => Set<BenefitType>();
    public DbSet<BenefitProvider> Providers => Set<BenefitProvider>();
    public DbSet<BenefitPlan> Plans => Set<BenefitPlan>();
    public DbSet<BenefitPlanRevision> PlanRevisions => Set<BenefitPlanRevision>();

    public static void Configure(DbContextOptionsBuilder options, string? connection = null) =>
        options.UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "benefits"));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("benefits");
        model.Entity<AuditEntry>().HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });

        model.Entity<BenefitCategory>(entity =>
        {
            entity.ToTable("Categories", table => table.HasCheckConstraint("CK_Benefits_Category_SortOrder", "[SortOrder] BETWEEN 0 AND 9999"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });

        model.Entity<BenefitType>(entity =>
        {
            entity.ToTable("Types", table => table.HasCheckConstraint("CK_Benefits_Type_AdministrationMethod", "[AdministrationMethod] BETWEEN 1 AND 5"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });

        model.Entity<BenefitProvider>(entity =>
        {
            entity.ToTable("Providers", table => table.HasCheckConstraint("CK_Benefits_Provider_Kind", "[Kind] BETWEEN 1 AND 5"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.ContactPerson).HasMaxLength(150);
            entity.Property(x => x.Email).HasMaxLength(254);
            entity.Property(x => x.Phone).HasMaxLength(30);
            entity.Property(x => x.Address).HasMaxLength(500);
            entity.Property(x => x.Notes).HasMaxLength(2000);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });

        model.Entity<BenefitPlan>(entity =>
        {
            entity.ToTable("Plans", table => table.HasCheckConstraint("CK_Benefits_Plan_Status", "[Status] BETWEEN 1 AND 3"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });

        model.Entity<BenefitPlanRevision>(entity =>
        {
            entity.ToTable("PlanRevisions");
            entity.Property(x => x.CategoryName).HasMaxLength(100);
            entity.Property(x => x.BenefitTypeName).HasMaxLength(100);
            entity.Property(x => x.ProviderName).HasMaxLength(150);
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.PlanId, x.Number }).IsUnique();
            entity.HasOne<BenefitPlan>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PlanId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public static class BenefitsRegistration
{
    public static IServiceCollection AddBenefits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<BenefitsDbContext>(options =>
            BenefitsDbContext.Configure(options, configuration.GetConnectionString("HrisSys")));
        services.AddScoped<IBenefitCatalog, BenefitCatalogRepository>();
        services.AddScoped<BenefitCatalogService>();
        services.AddScoped<BenefitPlanService>();
        return services;
    }
}

internal sealed class BenefitCatalogRepository(BenefitsDbContext db) : IBenefitCatalog
{
    public Task<BenefitCategory[]> CategoriesAsync(Guid companyId, CancellationToken ct) =>
        db.Categories.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToArrayAsync(ct);

    public Task<BenefitCategory?> CategoryAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Categories.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitType[]> TypesAsync(Guid companyId, CancellationToken ct) =>
        db.Types.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<BenefitType?> TypeAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Types.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitProvider[]> ProvidersAsync(Guid companyId, CancellationToken ct) =>
        db.Providers.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<BenefitProvider?> ProviderAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Providers.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitPlan[]> PlansAsync(Guid companyId, CancellationToken ct) =>
        db.Plans.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Code).ToArrayAsync(ct);

    public Task<BenefitPlan?> PlanAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Plans.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitPlanRevision[]> RevisionsAsync(Guid companyId, Guid planId, CancellationToken ct) =>
        db.PlanRevisions.AsNoTracking().Where(x => x.CompanyId == companyId && x.PlanId == planId)
            .OrderByDescending(x => x.Number).ToArrayAsync(ct);

    public void Add(BenefitCategory value) => db.Categories.Add(value);
    public void Add(BenefitType value) => db.Types.Add(value);
    public void Add(BenefitProvider value) => db.Providers.Add(value);
    public void Add(BenefitPlan value) => db.Plans.Add(value);
    public void Add(BenefitPlanRevision value) => db.PlanRevisions.Add(value);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
