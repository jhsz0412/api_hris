using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class ServiceAccountCredentialConfiguration : IEntityTypeConfiguration<ServiceAccountCredential>
{
    public void Configure(EntityTypeBuilder<ServiceAccountCredential> builder)
    {
        builder.ToTable("ServiceAccountCredentials");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.SecretHash).HasMaxLength(512);
        builder.HasOne<ServiceAccount>().WithMany().HasForeignKey(x => x.ServiceAccountId);
        builder.HasIndex(x => new { x.ServiceAccountId, x.RevokedAtUtc, x.ExpiresAtUtc });
        builder.Property(x => x.RowVersion).IsRowVersion();
    }
}
