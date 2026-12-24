using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Navigation.Domain.Entities;

namespace Navigation.Infrastructure.Persistence.Configurations;

public sealed class MenuItemConfiguration : IEntityTypeConfiguration<MenuItem>
{
    public void Configure(EntityTypeBuilder<MenuItem> builder)
    {
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_MenuItems_SortOrder", "[SortOrder] >= 0");
            t.HasCheckConstraint("CK_MenuItems_ParentSelf", "[ParentMenuItemId] IS NULL OR [ParentMenuItemId] <> [Id]");
            t.HasCheckConstraint("CK_MenuItems_Target",
                "([MenuType] = 'Group' AND [Route] IS NULL AND [ExternalUrl] IS NULL AND [OpenInNewTab] = 0) OR " +
                "([MenuType] = 'InternalLink' AND [Route] IS NOT NULL AND [ExternalUrl] IS NULL) OR " +
                "([MenuType] = 'ExternalLink' AND [Route] IS NULL AND [ExternalUrl] IS NOT NULL)");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Label).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.Icon).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Route).HasMaxLength(256);
        builder.Property(x => x.ExternalUrl).HasMaxLength(2048);
        builder.Property(x => x.MenuType).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.PermissionMatchMode).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasOne<MenuSection>().WithMany().HasForeignKey(x => x.MenuSectionId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<MenuItem>().WithMany().HasForeignKey(x => x.ParentMenuItemId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(x => new { x.MenuSectionId, x.ParentMenuItemId, x.SortOrder });
        builder.HasIndex(x => x.ParentMenuItemId);
    }
}
