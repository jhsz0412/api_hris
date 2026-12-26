using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeePersonalInformationConfiguration : IEntityTypeConfiguration<EmployeePersonalInformation>
{
    public void Configure(EntityTypeBuilder<EmployeePersonalInformation> builder)
    {
        builder.HasKey(x => x.EmployeeId);
        builder.Property(x => x.BirthPlace).HasMaxLength(200);
        builder.Property(x => x.SexCode).HasMaxLength(30);
        builder.Property(x => x.CivilStatusCode).HasMaxLength(30);
        builder.Property(x => x.Citizenship).HasMaxLength(3);
        builder.Property(x => x.BloodType).HasMaxLength(30);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasOne<Employee>().WithOne().HasForeignKey<EmployeePersonalInformation>(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
