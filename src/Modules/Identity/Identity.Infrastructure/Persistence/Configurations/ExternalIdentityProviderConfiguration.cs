using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class ExternalIdentityProviderConfiguration : IEntityTypeConfiguration<ExternalIdentityProvider>
{
    public void Configure(EntityTypeBuilder<ExternalIdentityProvider> builder)
    {
        builder.ToTable("ExternalIdentityProviders");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(100);
        builder.Property(x => x.ProviderKey).HasMaxLength(64);
        builder.HasIndex(x => x.ProviderKey).IsUnique();
        builder.Property(x => x.Authority).HasMaxLength(512);
        builder.Property(x => x.ClientId).HasMaxLength(256);
        builder.Property(x => x.SecretReference).HasMaxLength(128);
        builder.Property(x => x.RowVersion).IsRowVersion();
    }
}
