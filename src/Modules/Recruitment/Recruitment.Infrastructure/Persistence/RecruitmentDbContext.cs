using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

public sealed class RecruitmentDbContext(DbContextOptions<RecruitmentDbContext> options,
    IHttpContextAccessor? http = null) : AuditedDbContext(options, http)
{
    public DbSet<RecruitmentReference> References => Set<RecruitmentReference>();
    public DbSet<RecruitmentPipeline> Pipelines => Set<RecruitmentPipeline>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("recruitment");
        builder.Entity<AuditEntry>(audit =>
        {
            audit.ToTable("AuditLogs");
            audit.HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });
        });
        builder.Entity<RecruitmentReference>(reference =>
        {
            ConfigureSetting(reference);
            reference.ToTable("References", table =>
            {
                table.HasCheckConstraint("CK_References_Kind", "[Kind] BETWEEN 1 AND 9");
                table.HasCheckConstraint("CK_References_SortOrder", "[SortOrder] BETWEEN 0 AND 9999");
            });
            reference.HasIndex(x => new { x.CompanyId, x.Kind, x.Code }).IsUnique();
        });
        builder.Entity<RecruitmentPipeline>(pipeline =>
        {
            ConfigureSetting(pipeline);
            pipeline.ToTable("Pipelines", table => table.HasCheckConstraint("CK_Pipelines_Revision", "[Revision] > 0"));
            pipeline.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
            pipeline.HasMany(x => x.Stages).WithOne().HasForeignKey(x => new { x.CompanyId, Id = x.PipelineId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<RecruitmentPipelineStage>(stage =>
        {
            stage.ToTable("PipelineStages", table => table.HasCheckConstraint("CK_PipelineStages_Position", "[Position] BETWEEN 1 AND 40"));
            stage.HasKey(x => new { x.CompanyId, x.PipelineId, x.StageId });
            stage.HasOne<RecruitmentReference>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.StageId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureSetting<T>(EntityTypeBuilder<T> builder) where T : RecruitmentSetting
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(30).IsUnicode(false);
        builder.Property(x => x.Name).HasMaxLength(100);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();
    }
}
