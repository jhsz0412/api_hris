using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeDocumentTypeConfiguration : IEntityTypeConfiguration<EmployeeDocumentType>
{
    public void Configure(EntityTypeBuilder<EmployeeDocumentType> builder)
    {
        builder.Property(x => x.Code).HasMaxLength(30);
        builder.Property(x => x.NormalizedCode).HasMaxLength(30);
        builder.Property(x => x.Name).HasMaxLength(100);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.Category).HasMaxLength(30).HasDefaultValue("OTHER");
        builder.Property(x => x.GracePeriodDays).HasDefaultValue(0);
        builder.Property(x => x.ExpirationReminderDays)
            .HasDefaultValue(EmployeeDocumentRules.ExpiringSoonDays);
        builder.Property(x => x.AllowsEmployeeSelfService).HasDefaultValue(false);
        builder.Property(x => x.RequiresExpiration).HasDefaultValue(false);
        builder.Property(x => x.AllowedExtensions).HasMaxLength(100)
            .HasDefaultValue(EmployeeDocumentRules.DefaultAllowedExtensions);
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        builder.Property(x => x.SortOrder).HasDefaultValue(0);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.NormalizedCode).IsUnique();
        builder.HasIndex(x => x.Name).IsUnique();
        builder.HasOne<Department>().WithMany().HasForeignKey(x => x.RequiredDepartmentId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Position>().WithMany().HasForeignKey(x => x.RequiredPositionId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmploymentType>().WithMany().HasForeignKey(x => x.RequiredEmploymentTypeId)
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmploymentStatus>().WithMany().HasForeignKey(x => x.RequiredEmploymentStatusId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
