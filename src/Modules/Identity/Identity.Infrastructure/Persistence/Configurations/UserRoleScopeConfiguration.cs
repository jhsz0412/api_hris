using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class UserRoleScopeConfiguration : IEntityTypeConfiguration<UserRoleScope>
{
    public void Configure(EntityTypeBuilder<UserRoleScope> b)
    {
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ScopeType).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x => new { x.UserRoleId, x.ScopeType, x.DepartmentId }).IsUnique().HasFilter(null);
        b.ToTable(t => t.HasCheckConstraint("CK_UserRoleScopes_Target",
            "([ScopeType] = 'Department' AND [DepartmentId] IS NOT NULL) OR ([ScopeType] IN ('Own','Team','Organization') AND [DepartmentId] IS NULL)"));
    }
}
