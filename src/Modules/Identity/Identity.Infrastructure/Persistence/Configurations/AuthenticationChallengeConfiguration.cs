using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class AuthenticationChallengeConfiguration : IEntityTypeConfiguration<AuthenticationChallenge>
{
    public void Configure(EntityTypeBuilder<AuthenticationChallenge> builder)
    {
        builder.ToTable("AuthenticationChallenges");
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property<Guid?>("CreatedByUserId");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.PrimaryMethod).HasMaxLength(64);
        builder.Property(x => x.ChallengeTokenHash).IsUnicode(false).HasMaxLength(64);
        builder.HasIndex(x => x.ChallengeTokenHash).IsUnique();
        builder.HasIndex(x => x.ExpiresAtUtc);
        builder.Property(x => x.AttemptCount).IsConcurrencyToken();
        builder.Property(x => x.CompletedAtUtc).IsConcurrencyToken();
    }
}
