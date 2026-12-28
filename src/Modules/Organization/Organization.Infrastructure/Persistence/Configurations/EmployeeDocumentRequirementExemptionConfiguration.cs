using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeDocumentRequirementExemptionConfiguration
    : IEntityTypeConfiguration<EmployeeDocumentRequirementExemption>
{
    public void Configure(EntityTypeBuilder<EmployeeDocumentRequirementExemption> builder)
    {
        builder.Property(x => x.Reason).HasMaxLength(1000);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.DocumentTypeId });
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmployeeDocumentType>().WithMany().HasForeignKey(x => x.DocumentTypeId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
