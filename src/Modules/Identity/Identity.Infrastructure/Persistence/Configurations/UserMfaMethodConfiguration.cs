using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class UserMfaMethodConfiguration : IEntityTypeConfiguration<UserMfaMethod>
{
    public void Configure(EntityTypeBuilder<UserMfaMethod> builder)
    {
        builder.ToTable("UserMfaMethods");
        builder.HasKey(x => x.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property<Guid?>("CreatedByUserId");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.MethodType).HasMaxLength(32);
        builder.HasIndex(x => new { x.UserId, x.MethodType }).IsUnique();
        builder.Property(x => x.LastUsedTimeStep).IsConcurrencyToken();
    }
}
