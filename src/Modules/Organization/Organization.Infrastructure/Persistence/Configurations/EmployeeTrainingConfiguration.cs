using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeTrainingConfiguration : IEntityTypeConfiguration<EmployeeTraining>
{
    public void Configure(EntityTypeBuilder<EmployeeTraining> builder)
    {
        builder.Property(x => x.TrainingTitle).HasMaxLength(200);
        builder.Property(x => x.Provider).HasMaxLength(200);
        builder.Property(x => x.TrainingHours).HasPrecision(8, 2);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.EmployeeId);
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_EmployeeTrainings_Dates", "[EndDate] IS NULL OR [EndDate] >= [StartDate]");
            t.HasCheckConstraint("CK_EmployeeTrainings_Hours", "[TrainingHours] > 0");
        });
    }
}
