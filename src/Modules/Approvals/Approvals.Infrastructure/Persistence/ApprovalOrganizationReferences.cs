using Approvals.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Approvals.Infrastructure.Persistence;

// Organization owns these tables. This model uses only the keys required by its foreign keys.
internal sealed class ApprovalCompanyReference { public Guid Id { get; set; } }
internal sealed class ApprovalEmploymentReference { public Guid Id { get; set; } public Guid CompanyId { get; set; } }
internal sealed class ApprovalDepartmentReference { public Guid Id { get; set; } public Guid CompanyId { get; set; } }

internal sealed class ApprovalOrganizationReferences : IEntityTypeConfiguration<ApprovalCompanyReference>,
    IEntityTypeConfiguration<ApprovalEmploymentReference>, IEntityTypeConfiguration<ApprovalDepartmentReference>
{
    public void Configure(EntityTypeBuilder<ApprovalCompanyReference> b) =>
        b.ToTable("Companies", "Organization", t => t.ExcludeFromMigrations());

    public void Configure(EntityTypeBuilder<ApprovalEmploymentReference> b) =>
        b.ToTable("Employees", "Organization", t => t.ExcludeFromMigrations());

    public void Configure(EntityTypeBuilder<ApprovalDepartmentReference> b) =>
        b.ToTable("Departments", "Organization", t => t.ExcludeFromMigrations());
}

internal static class ApprovalMappings
{
    internal static void HasCompany<T>(this EntityTypeBuilder<T> b) where T : class, ICompanyApprovalRecord =>
        b.HasOne<ApprovalCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);

    internal static void HasEmployment<T>(this EntityTypeBuilder<T> b, string employeeId) where T : class, ICompanyApprovalRecord =>
        b.HasOne<ApprovalEmploymentReference>().WithMany().HasForeignKey(nameof(ICompanyApprovalRecord.CompanyId), employeeId)
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);

    internal static void IsUtc(this PropertyBuilder<DateTime> property) =>
        property.HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    internal static void IsUtc(this PropertyBuilder<DateTime?> property) =>
        property.HasConversion<DateTime>(value => value!.Value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
