using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeDocumentConfiguration : IEntityTypeConfiguration<EmployeeDocument>
{
    public void Configure(EntityTypeBuilder<EmployeeDocument> builder)
    {
        builder.Property(x => x.OriginalFileName).HasMaxLength(255);
        builder.Property(x => x.StorageKey).HasMaxLength(500);
        builder.Property(x => x.ContentType).HasMaxLength(100);
        builder.Property(x => x.VerificationStatus).HasConversion<string>().HasMaxLength(30)
            .HasDefaultValue(EmployeeDocumentVerificationStatus.Verified)
            .HasSentinel((EmployeeDocumentVerificationStatus)0);
        builder.Property(x => x.IssuingAuthority).HasMaxLength(200);
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.EmployeeId);
        builder.HasIndex(x => x.DocumentTypeId);
        builder.HasIndex(x => x.StorageKey).IsUnique();
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne(x => x.DocumentType).WithMany().HasForeignKey(x => x.DocumentTypeId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasMany(x => x.Versions).WithOne().HasForeignKey(v => v.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.VerificationHistory).WithOne().HasForeignKey(v => v.DocumentId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
