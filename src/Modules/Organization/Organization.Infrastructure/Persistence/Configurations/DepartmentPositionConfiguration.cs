using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class DepartmentPositionConfiguration : IEntityTypeConfiguration<DepartmentPosition>
{
    public void Configure(EntityTypeBuilder<DepartmentPosition> builder)
    {
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.DepartmentId, x.PositionId }).IsUnique();
        builder.HasIndex(x => x.PositionId);
        builder.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Position>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t =>
            t.HasCheckConstraint("CK_DepartmentPositions_AuthorizedHeadcount",
                "[AuthorizedHeadcount] IS NULL OR ([AuthorizedHeadcount] >= 0 AND [AuthorizedHeadcount] <= 100000)"));
    }
}
