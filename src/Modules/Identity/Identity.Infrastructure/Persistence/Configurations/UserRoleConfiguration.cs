using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne(x => x.Role).WithMany().HasForeignKey(x => new { x.CompanyId, x.RoleId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.UserId, x.RoleId, x.CompanyId }).IsUnique();
        b.HasMany(x => x.Scopes).WithOne().HasForeignKey(x => x.UserRoleId);
    }
}
