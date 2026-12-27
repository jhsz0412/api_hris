using Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Leave.Infrastructure.Persistence;

// Organization owns these tables. This model uses only the keys required by its foreign keys.
internal sealed class LeaveCompanyReference { public Guid Id { get; set; } }

internal sealed class LeaveEmploymentTypeReference
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
}

internal sealed class LeaveEmploymentReference
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
}

internal sealed class LeaveOrganizationReferences : IEntityTypeConfiguration<LeaveCompanyReference>,
    IEntityTypeConfiguration<LeaveEmploymentTypeReference>, IEntityTypeConfiguration<LeaveEmploymentReference>
{
    public void Configure(EntityTypeBuilder<LeaveCompanyReference> b) =>
        b.ToTable("Companies", "Organization", t => t.ExcludeFromMigrations());

    public void Configure(EntityTypeBuilder<LeaveEmploymentTypeReference> b) =>
        b.ToTable("EmploymentTypes", "Organization", t => t.ExcludeFromMigrations());

    public void Configure(EntityTypeBuilder<LeaveEmploymentReference> b) =>
        b.ToTable("Employees", "Organization", t => t.ExcludeFromMigrations());
}

internal static class LeaveMappings
{
    internal static void HasCompany<T>(this EntityTypeBuilder<T> b) where T : class, ICompanyLeaveRecord =>
        b.HasOne<LeaveCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);

    internal static void HasEmploymentType<T>(this EntityTypeBuilder<T> b, string employmentTypeId)
        where T : class, ICompanyLeaveRecord =>
        b.HasOne<LeaveEmploymentTypeReference>().WithMany()
            .HasForeignKey(nameof(ICompanyLeaveRecord.CompanyId), employmentTypeId)
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);

    internal static void HasEmployment<T>(this EntityTypeBuilder<T> b, string employeeId)
        where T : class, ICompanyLeaveRecord =>
        b.HasOne<LeaveEmploymentReference>().WithMany()
            .HasForeignKey(nameof(ICompanyLeaveRecord.CompanyId), employeeId)
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);

    internal static void IsUtc(this PropertyBuilder<DateTime> property) =>
        property.HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    internal static void IsUtc(this PropertyBuilder<DateTime?> property) =>
        property.HasConversion<DateTime>(value => value!.Value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
