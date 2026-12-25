using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmploymentStatusTransitionConfiguration : IEntityTypeConfiguration<EmploymentStatusTransition>
{
    public void Configure(EntityTypeBuilder<EmploymentStatusTransition> builder)
    {
        builder.HasKey(x => new { x.FromStatusId, x.ToStatusId });
        builder.HasOne<EmploymentStatus>().WithMany().HasForeignKey(x => x.FromStatusId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmploymentStatus>().WithMany().HasForeignKey(x => x.ToStatusId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t => t.HasCheckConstraint("CK_EmploymentStatusTransitions_DistinctStatuses",
            "[FromStatusId] <> [ToStatusId]"));
    }
}
