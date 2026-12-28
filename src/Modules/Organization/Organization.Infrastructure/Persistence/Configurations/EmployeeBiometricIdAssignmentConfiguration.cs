using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeBiometricIdAssignmentConfiguration : IEntityTypeConfiguration<EmployeeBiometricIdAssignment>
{
    public void Configure(EntityTypeBuilder<EmployeeBiometricIdAssignment> builder)
    {
        builder.Property(x => x.BiometricsId).HasMaxLength(50);
        builder.HasIndex(x => x.BiometricsId).IsUnique();
        builder.HasIndex(x => new { x.EmployeeId, x.AssignedAtUtc });
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
    }
}
