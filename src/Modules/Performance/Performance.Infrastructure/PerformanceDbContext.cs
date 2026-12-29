using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Performance.Application;
using Performance.Domain;

namespace Performance.Infrastructure;

public sealed class PerformanceDbContext(DbContextOptions<PerformanceDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<EvaluationTemplate> Templates => Set<EvaluationTemplate>();
    public DbSet<EvaluationTemplateRevision> Revisions => Set<EvaluationTemplateRevision>();
    public DbSet<EvaluationRatingScale> Scales => Set<EvaluationRatingScale>();
    public DbSet<EvaluationType> Types => Set<EvaluationType>();

    public static void Configure(DbContextOptionsBuilder options, string? connection = null) =>
        options.UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "performance"));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("performance");
        model.Entity<AuditEntry>().HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });
        model.Entity<EvaluationTemplate>(entity =>
        {
            entity.ToTable("Templates", table => table.HasCheckConstraint("CK_Performance_Template_Status", "[Status] BETWEEN 1 AND 3"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });
        model.Entity<EvaluationTemplateRevision>(entity =>
        {
            entity.Property(x => x.EvaluationTypeName).HasMaxLength(100);
            entity.Property(x => x.RatingScaleName).HasMaxLength(100);
            entity.HasIndex(x => new { x.CompanyId, x.TemplateId, x.Number }).IsUnique();
            entity.HasOne<EvaluationTemplate>().WithMany().HasForeignKey(x => new { x.CompanyId, x.TemplateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EvaluationRatingScale>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });
        model.Entity<EvaluationType>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });
    }
}

public static class PerformanceRegistration
{
    public static IServiceCollection AddPerformance(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<PerformanceDbContext>(options => PerformanceDbContext.Configure(options, configuration.GetConnectionString("HrisSys")));
        services.AddScoped<IPerformanceTemplates, PerformanceTemplateRepository>();
        services.AddScoped<EvaluationTemplateService>();
        return services;
    }
}

internal sealed class PerformanceTemplateRepository(PerformanceDbContext db) : IPerformanceTemplates
{
    public Task<EvaluationTemplate[]> TemplatesAsync(Guid companyId, CancellationToken ct) =>
        db.Templates.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Code).ToArrayAsync(ct);

    public Task<EvaluationRatingScale[]> ScalesAsync(Guid companyId, CancellationToken ct) =>
        db.Scales.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<EvaluationType[]> TypesAsync(Guid companyId, CancellationToken ct) =>
        db.Types.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<EvaluationTemplate?> TemplateAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Templates.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<EvaluationRatingScale?> ScaleAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Scales.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<EvaluationType?> TypeAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Types.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<EvaluationTemplateRevision[]> RevisionsAsync(Guid companyId, Guid templateId, CancellationToken ct) =>
        db.Revisions.AsNoTracking().Where(x => x.CompanyId == companyId && x.TemplateId == templateId)
            .OrderByDescending(x => x.Number).ToArrayAsync(ct);

    public void Add(EvaluationTemplate value) => db.Templates.Add(value);
    public void Add(EvaluationRatingScale value) => db.Scales.Add(value);
    public void Add(EvaluationType value) => db.Types.Add(value);
    public void Add(EvaluationTemplateRevision value) => db.Revisions.Add(value);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
