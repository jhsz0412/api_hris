using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(x => x.Username).HasMaxLength(100);
        builder.Property(x => x.NormalizedUsername).HasMaxLength(100);
        builder.HasIndex(x => x.NormalizedUsername).IsUnique();
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.NormalizedEmail).HasMaxLength(254);
        builder.HasIndex(x => x.NormalizedEmail).IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");
        builder.HasIndex(x => x.EmployeeId).IsUnique().HasFilter("[EmployeeId] IS NOT NULL");
        builder.Property(x => x.DeactivationReason).HasMaxLength(500);
        builder.Property(x => x.SecurityStamp).HasConversion<string>().HasMaxLength(64).IsConcurrencyToken();
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        builder.Property(x => x.LockoutEnabled).HasDefaultValue(true);
        builder.Property(x => x.AccessFailedCount).HasDefaultValue(0);
        builder.Property(x => x.MustChangePassword).HasDefaultValue(false);
        builder.HasMany(x => x.Roles).WithMany().UsingEntity("UserRoles");
    }
}
