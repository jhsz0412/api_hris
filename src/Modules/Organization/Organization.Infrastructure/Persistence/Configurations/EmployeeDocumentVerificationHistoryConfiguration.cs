using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeDocumentVerificationHistoryConfiguration
    : IEntityTypeConfiguration<EmployeeDocumentVerificationHistory>
{
    public void Configure(EntityTypeBuilder<EmployeeDocumentVerificationHistory> builder)
    {
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Action).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Reason).HasMaxLength(1000);
        builder.Property(x => x.OccurredAtUtc).HasColumnType("datetime2");
        builder.HasIndex(x => new { x.DocumentId, x.OccurredAtUtc });
    }
}
