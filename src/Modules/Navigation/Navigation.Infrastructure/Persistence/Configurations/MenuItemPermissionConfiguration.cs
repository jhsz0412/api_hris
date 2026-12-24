using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Navigation.Domain.Entities;

namespace Navigation.Infrastructure.Persistence.Configurations;

public sealed class MenuItemPermissionConfiguration : IEntityTypeConfiguration<MenuItemPermission>
{
    public void Configure(EntityTypeBuilder<MenuItemPermission> builder)
    {
        builder.HasKey(x => new { x.MenuItemId, x.PermissionCode });
        builder.Property(x => x.PermissionCode).HasMaxLength(128).IsRequired();
        builder.HasOne<MenuItem>().WithMany(x => x.Permissions).HasForeignKey(x => x.MenuItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
