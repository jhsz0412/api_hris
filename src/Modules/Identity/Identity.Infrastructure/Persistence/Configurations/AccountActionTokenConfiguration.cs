using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class AccountActionTokenConfiguration : IEntityTypeConfiguration<AccountActionToken>
{
    public void Configure(EntityTypeBuilder<AccountActionToken> builder)
    {
        builder.ToTable("AccountActionTokens");
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.TokenHash).IsUnicode(false).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => new { x.UserId, x.Purpose, x.ExpiresAtUtc })
            .HasFilter("[ConsumedAtUtc] IS NULL AND [RevokedAtUtc] IS NULL");
        builder.Property(x => x.ConsumedAtUtc).IsConcurrencyToken();
        builder.Property(x => x.RevokedAtUtc).IsConcurrencyToken();
        builder.Property(x => x.RowVersion).IsRowVersion();
    }
}
