using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class MfaRecoveryCodeConfiguration : IEntityTypeConfiguration<MfaRecoveryCode>
{
    public void Configure(EntityTypeBuilder<MfaRecoveryCode> builder)
    {
        builder.ToTable("MfaRecoveryCodes");
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property<Guid?>("CreatedByUserId");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.CodeHash).IsUnicode(false).HasMaxLength(64);
        builder.HasIndex(x => new { x.UserId, x.CodeHash }).IsUnique();
        builder.Property(x => x.UsedAtUtc).IsConcurrencyToken();
        builder.Property(x => x.RevokedAtUtc).IsConcurrencyToken();
    }
}
