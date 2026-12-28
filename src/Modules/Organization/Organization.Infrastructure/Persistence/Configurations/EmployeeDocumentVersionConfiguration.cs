using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeDocumentVersionConfiguration : IEntityTypeConfiguration<EmployeeDocumentVersion>
{
    public void Configure(EntityTypeBuilder<EmployeeDocumentVersion> builder)
    {
        builder.Property(x => x.OriginalFileName).HasMaxLength(255);
        builder.Property(x => x.StorageKey).HasMaxLength(500);
        builder.Property(x => x.ContentType).HasMaxLength(100);
        builder.Property(x => x.ContentSha256).HasMaxLength(64);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.DocumentId, x.VersionNumber }).IsUnique();
        builder.HasIndex(x => x.StorageKey).IsUnique();
        builder.HasIndex(x => x.ContentSha256);
    }
}
