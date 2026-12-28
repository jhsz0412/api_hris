using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.Property(x => x.EmployeeNumber).HasMaxLength(50);
        builder.Property(x => x.FirstName).HasMaxLength(100);
        builder.Property(x => x.MiddleName).HasMaxLength(100);
        builder.Property(x => x.LastName).HasMaxLength(100);
        builder.Property(x => x.NameSuffix).HasMaxLength(20);
        builder.Property(x => x.PreferredName).HasMaxLength(100);
        builder.Property(x => x.SexCode).HasMaxLength(30);
        builder.Property(x => x.CivilStatusCode).HasMaxLength(30);
        builder.Property(x => x.NationalityCode).HasMaxLength(3);
        builder.Property(x => x.WorkEmail).HasMaxLength(254);
        builder.Property(x => x.WorkPhone).HasMaxLength(30);
        builder.Property(x => x.WorkPhoneExtension).HasMaxLength(10);
        builder.Property(x => x.ProfilePhoto).HasMaxLength(500);
        builder.Property(x => x.NormalizedEmployeeNumber).HasMaxLength(50);
        builder.HasIndex(x => x.NormalizedEmployeeNumber).IsUnique();
        builder.Property(x => x.BiometricsId).HasMaxLength(50);
        builder.HasIndex(x => x.BiometricsId).IsUnique().HasFilter("[BiometricsId] IS NOT NULL");
        builder.Property(x => x.IsArchived).HasDefaultValue(false);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Position>().WithMany().HasForeignKey(x => x.PositionId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmploymentType>().WithMany().HasForeignKey(x => x.EmploymentTypeId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<EmploymentStatus>().WithMany().HasForeignKey(x => x.EmploymentStatusId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<WorkLocation>().WithMany().HasForeignKey(x => x.WorkLocationId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<SeparationReason>().WithMany().HasForeignKey(x => x.SeparationReasonId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.ReportsToEmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Employees_Supervisor", "[ReportsToEmployeeId] <> [Id]");
            t.HasCheckConstraint("CK_Employees_Dates", "[CurrentEmploymentStartDate] >= [OriginalHireDate] AND ([SeparationDate] IS NULL OR [SeparationDate] >= [CurrentEmploymentStartDate])");
        });
    }
}
