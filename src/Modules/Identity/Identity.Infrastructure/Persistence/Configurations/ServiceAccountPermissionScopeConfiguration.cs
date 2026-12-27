using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class ServiceAccountPermissionScopeConfiguration : IEntityTypeConfiguration<ServiceAccountPermissionScope>
{
    public void Configure(EntityTypeBuilder<ServiceAccountPermissionScope> builder)
    {
        builder.ToTable("ServiceAccountPermissionScopes", table => table.HasCheckConstraint(
            "CK_ServiceAccountPermissionScopes_Scope",
            "([ScopeType] = 'Department' AND [DepartmentId] IS NOT NULL AND [DepartmentId] <> '00000000-0000-0000-0000-000000000000') " +
            "OR ([ScopeType] = 'Organization' AND [DepartmentId] IS NULL)"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ScopeType).HasConversion<string>().HasMaxLength(32);
        builder.HasOne<ServiceAccountPermission>().WithMany(x => x.Scopes)
            .HasForeignKey(x => new { x.ServiceAccountId, x.PermissionId });
        // Include NULL in the unique index so an organization grant cannot be repeated.
        builder.HasIndex(x => new { x.ServiceAccountId, x.PermissionId, x.CompanyId, x.ScopeType, x.DepartmentId })
            .IsUnique().HasFilter(null);
    }
}
