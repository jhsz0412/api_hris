using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeGovernmentIdentificationConfiguration : IEntityTypeConfiguration<EmployeeGovernmentIdentification>
{
    public void Configure(EntityTypeBuilder<EmployeeGovernmentIdentification> builder)
    {
        builder.Property(x => x.IdType).HasMaxLength(30);
        builder.Property(x => x.Number).HasMaxLength(30);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.EmployeeId);
        builder.HasIndex(x => new { x.EmployeeId, x.IdType }).IsUnique()
            .HasFilter("[IdType] <> N'Other'")
            .HasDatabaseName("UX_EmployeeGovernmentIdentifications_Employee_Type");
        builder.HasIndex(x => new { x.EmployeeId, x.IdType, x.Number }).IsUnique()
            .HasDatabaseName("UX_EmployeeGovernmentIdentifications_Employee_Type_Number");
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t => t.HasCheckConstraint("CK_EmployeeGovernmentIdentifications_Dates",
            "[IssueDate] IS NULL OR [ExpiryDate] IS NULL OR [ExpiryDate] >= [IssueDate]"));
    }
}
