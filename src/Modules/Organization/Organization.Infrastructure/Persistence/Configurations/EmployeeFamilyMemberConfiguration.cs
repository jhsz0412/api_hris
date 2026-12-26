using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class EmployeeFamilyMemberConfiguration : IEntityTypeConfiguration<EmployeeFamilyMember>
{
    public void Configure(EntityTypeBuilder<EmployeeFamilyMember> builder)
    {
        builder.Property(x => x.FullName).HasMaxLength(200);
        builder.Property(x => x.Relationship).HasMaxLength(30);
        builder.Property(x => x.SexCode).HasMaxLength(30);
        builder.Property(x => x.Occupation).HasMaxLength(100);
        builder.Property(x => x.Employer).HasMaxLength(200);
        builder.Property(x => x.ContactNumber).HasMaxLength(30);
        builder.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.EmployeeId);
        builder.HasIndex(x => x.EmployeeId).IsUnique().HasFilter("[Relationship] = N'Spouse'")
            .HasDatabaseName("UX_EmployeeFamilyMembers_Spouse");
        builder.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
    }
}
