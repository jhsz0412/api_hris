using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeAssignmentConfiguration : IEntityTypeConfiguration<EmployeeAssignment>
{
    public void Configure(EntityTypeBuilder<EmployeeAssignment> builder)
    {
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.EmployeeId, x.DepartmentId, x.PositionId, x.EffectiveFrom }).IsUnique();
        builder.HasIndex(x => x.EmployeeId).IsUnique().HasFilter("[EffectiveTo] IS NULL AND [IsPrimary] = 1")
            .HasDatabaseName("UX_EmployeeAssignments_Current");
        builder.HasIndex(x => x.DepartmentId);
        builder.HasIndex(x => x.PositionId);
        builder.HasIndex(x => x.EmploymentTypeId);
        builder.HasIndex(x => x.PersonnelActionId);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.SupervisorEmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Position>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmploymentType>().WithMany().HasForeignKey(x => x.EmploymentTypeId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_EmployeeAssignments_EffectiveDates",
                "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
            t.HasCheckConstraint("CK_EmployeeAssignments_Supervisor",
                "[SupervisorEmployeeId] IS NULL OR [SupervisorEmployeeId] <> [EmployeeId]");
        });
    }
}
