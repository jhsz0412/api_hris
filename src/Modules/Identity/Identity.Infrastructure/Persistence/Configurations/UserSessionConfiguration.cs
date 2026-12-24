using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> b)
    {
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.AccessVersion).HasMaxLength(64);
        b.Property(x => x.AuthenticationMethod).HasMaxLength(256);
        b.Property(x => x.RevocationReason).HasMaxLength(128);
        b.Property(x => x.DeviceLabel).HasMaxLength(100);
        b.Property(x => x.UserAgent).HasMaxLength(256);
        b.Property(x => x.CreatedIpAddress).HasMaxLength(45);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.UserId, x.RevokedAtUtc });
    }
}
