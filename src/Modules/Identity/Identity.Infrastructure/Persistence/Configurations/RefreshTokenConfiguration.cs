using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.HasOne<UserSession>().WithMany().HasForeignKey(x => x.UserSessionId);
        b.HasOne<RefreshToken>().WithMany().HasForeignKey(x => x.ReplacedByTokenId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.Property(x => x.ConsumedAtUtc).IsConcurrencyToken();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
