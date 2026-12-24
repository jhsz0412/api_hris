using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class ServiceAccountPermissionConfiguration : IEntityTypeConfiguration<ServiceAccountPermission>
{
    public void Configure(EntityTypeBuilder<ServiceAccountPermission> builder)
    {
        builder.ToTable("ServiceAccountPermissions");
        builder.HasKey(x => new { x.ServiceAccountId, x.PermissionId });
        builder.HasOne<ServiceAccount>().WithMany().HasForeignKey(x => x.ServiceAccountId);
        builder.HasOne<Permission>().WithMany().HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Restrict);
    }
}
