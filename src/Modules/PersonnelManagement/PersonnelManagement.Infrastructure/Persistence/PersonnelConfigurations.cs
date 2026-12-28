using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure.Persistence;

// Organization owns the Companies table. This model uses only the key required by its foreign keys.
internal sealed class PersonnelCompanyReference
{
    public Guid Id { get; set; }
}

internal sealed class PersonnelCompanyReferenceConfiguration : IEntityTypeConfiguration<PersonnelCompanyReference>
{
    public void Configure(EntityTypeBuilder<PersonnelCompanyReference> b) =>
        b.ToTable("Companies", "Organization", table => table.ExcludeFromMigrations());
}

internal abstract class PersonnelReferenceConfiguration<T> : IEntityTypeConfiguration<T>
    where T : PersonnelReferenceRecord
{
    protected abstract string TableName { get; }
    protected abstract string ConstraintPrefix { get; }

    public void Configure(EntityTypeBuilder<T> b)
    {
        b.ToTable(TableName, t =>
        {
            t.HasCheckConstraint($"CK_{ConstraintPrefix}_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0");
        });
        b.HasKey(x => x.Id);
        b.HasOne<PersonnelCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId)
            .OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.NormalizedCode).HasMaxLength(30);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedCode }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.IsActive });
    }
}

internal sealed class ContractTypeConfiguration : PersonnelReferenceConfiguration<ContractType>
{
    protected override string TableName => "ContractTypes";
    protected override string ConstraintPrefix => "ContractTypes";
}

internal sealed class EmployeeMovementTypeConfiguration : PersonnelReferenceConfiguration<EmployeeMovementType>
{
    protected override string TableName => "EmployeeMovementTypes";
    protected override string ConstraintPrefix => "EmployeeMovementTypes";
}

internal static class PersonnelMappings
{
    internal static void IsUtc(this PropertyBuilder<DateTime> property) =>
        property.HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    internal static void IsUtc(this PropertyBuilder<DateTime?> property) =>
        property.HasConversion<DateTime>(value => value!.Value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
