using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class AuditRetentionPolicyConfiguration : IEntityTypeConfiguration<AuditRetentionPolicy>
{
    public void Configure(EntityTypeBuilder<AuditRetentionPolicy> builder)
    {
        builder.ToTable("AuditRetentionPolicies");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RetentionUnit).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.ToTable(t => t.HasCheckConstraint("CK_AuditRetentionPolicies_Value",
            "([RetentionValue] >= 1 AND [RetentionValue] <= 3650)"));
    }
}
