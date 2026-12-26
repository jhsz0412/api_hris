using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeEducationConfiguration : IEntityTypeConfiguration<EmployeeEducation>
{
    public void Configure(EntityTypeBuilder<EmployeeEducation> builder)
    {
        builder.Property(x => x.EducationLevel).HasMaxLength(100);
        builder.Property(x => x.School).HasMaxLength(200);
        builder.Property(x => x.Degree).HasMaxLength(200);
        builder.Property(x => x.Honors).HasMaxLength(200);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.EmployeeId);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t => t.HasCheckConstraint("CK_EmployeeEducations_Dates",
            "[EndDate] IS NULL OR [EndDate] >= [StartDate]"));
    }
}
