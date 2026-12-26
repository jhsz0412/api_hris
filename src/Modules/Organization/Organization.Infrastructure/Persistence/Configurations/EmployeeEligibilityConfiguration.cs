using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeEligibilityConfiguration : IEntityTypeConfiguration<EmployeeEligibility>
{
    public void Configure(EntityTypeBuilder<EmployeeEligibility> builder)
    {
        builder.Property(x => x.EligibilityType).HasMaxLength(200);
        builder.Property(x => x.Rating).HasMaxLength(50);
        builder.Property(x => x.LicenseReference).HasMaxLength(100);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.EmployeeId);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
    }
}
