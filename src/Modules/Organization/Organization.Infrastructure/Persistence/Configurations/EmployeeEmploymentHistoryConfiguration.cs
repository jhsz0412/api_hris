using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeEmploymentHistoryConfiguration : IEntityTypeConfiguration<EmployeeEmploymentHistory>
{
    public void Configure(EntityTypeBuilder<EmployeeEmploymentHistory> builder)
    {
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.EmployeeId, x.EffectiveDate });
        builder.HasIndex(x => x.PreviousStatusId);
        builder.HasIndex(x => x.NewStatusId);
        builder.HasIndex(x => x.PersonnelActionId);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmploymentStatus>().WithMany().HasForeignKey(x => x.PreviousStatusId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmploymentStatus>().WithMany().HasForeignKey(x => x.NewStatusId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t =>
            t.HasCheckConstraint("CK_EmployeeEmploymentHistories_StatusChange",
                "[PreviousStatusId] IS NULL OR [PreviousStatusId] <> [NewStatusId]"));
    }
}
