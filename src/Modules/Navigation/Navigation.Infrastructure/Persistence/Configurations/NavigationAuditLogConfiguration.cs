using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Navigation.Domain.Entities;

namespace Navigation.Infrastructure.Persistence.Configurations;

public sealed class NavigationAuditLogConfiguration : IEntityTypeConfiguration<NavigationAuditLog>
{
    public void Configure(EntityTypeBuilder<NavigationAuditLog> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EntityType).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(64).IsRequired();
        builder.Property(x => x.CorrelationId).HasMaxLength(128);
        builder.HasIndex(x => new { x.EntityType, x.EntityId, x.PerformedAtUtc });
        builder.HasIndex(x => x.PerformedAtUtc);
    }
}
