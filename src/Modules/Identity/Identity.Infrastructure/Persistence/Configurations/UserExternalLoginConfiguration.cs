using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class UserExternalLoginConfiguration : IEntityTypeConfiguration<UserExternalLogin>
{
    public void Configure(EntityTypeBuilder<UserExternalLogin> builder)
    {
        builder.ToTable("UserExternalLogins");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Issuer).HasMaxLength(512).UseCollation("Latin1_General_100_BIN2");
        builder.Property(x => x.Subject).HasMaxLength(255).UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(x => new { x.Issuer, x.Subject }).IsUnique();
        builder.HasIndex(x => new { x.UserId, x.ExternalIdentityProviderId }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ExternalIdentityProvider>().WithMany().HasForeignKey(x => x.ExternalIdentityProviderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.RowVersion).IsRowVersion();
    }
}
