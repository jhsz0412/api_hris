using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeContactInformationConfiguration : IEntityTypeConfiguration<EmployeeContactInformation>
{
    public void Configure(EntityTypeBuilder<EmployeeContactInformation> builder)
    {
        builder.HasKey(x => x.EmployeeId);
        builder.Property(x => x.PersonalEmail).HasMaxLength(254);
        builder.Property(x => x.MobileNumber).HasMaxLength(30);
        builder.Property(x => x.TelephoneNumber).HasMaxLength(30);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasOne<Employee>().WithOne().HasForeignKey<EmployeeContactInformation>(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
