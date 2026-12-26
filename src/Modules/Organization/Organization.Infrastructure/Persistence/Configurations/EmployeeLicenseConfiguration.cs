using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeLicenseConfiguration : IEntityTypeConfiguration<EmployeeLicense>
{
    public void Configure(EntityTypeBuilder<EmployeeLicense> builder)
    {
        builder.Property(x => x.LicenseName).HasMaxLength(200);
        builder.Property(x => x.LicenseNumber).HasMaxLength(100);
        builder.Property(x => x.IssuingAuthority).HasMaxLength(200);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.EmployeeId);
        builder.HasIndex(x => new { x.EmployeeId, x.LicenseNumber }).IsUnique()
            .HasDatabaseName("UX_EmployeeLicenses_Employee_Number");
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t => t.HasCheckConstraint("CK_EmployeeLicenses_Dates",
            "[ExpirationDate] IS NULL OR [ExpirationDate] >= [IssueDate]"));
    }
}
