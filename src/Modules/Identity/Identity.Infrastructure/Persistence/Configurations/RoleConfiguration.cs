using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.Property(x => x.Name).HasMaxLength(64);
        builder.Property(x => x.NormalizedName).HasMaxLength(64);
        builder.HasIndex(x => new { x.CompanyId, x.NormalizedName }).IsUnique();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasMany(x => x.Permissions).WithMany().UsingEntity<RolePermission>(
            j => j.HasOne<Permission>().WithMany().HasForeignKey(x => x.PermissionId),
            j => j.HasOne<Role>().WithMany().HasForeignKey(x => x.RoleId),
            j => { j.ToTable("RolePermissions"); j.HasKey(x => new { x.RoleId, x.PermissionId }); });
    }
}
