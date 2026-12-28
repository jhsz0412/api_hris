using EmployeeRelations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class EmployeeRelationsCompanyReferenceConfiguration : IEntityTypeConfiguration<EmployeeRelationsCompanyReference>
{
    public void Configure(EntityTypeBuilder<EmployeeRelationsCompanyReference> b)
    {
        b.ToTable("Companies", "Organization", table => table.ExcludeFromMigrations());
        b.HasKey(x => x.Id);
    }
}

internal abstract class EmployeeRelationsReferenceConfiguration<T> : IEntityTypeConfiguration<T>
    where T : EmployeeRelationsReferenceRecord
{
    protected abstract string TableName { get; }
    protected abstract string ConstraintPrefix { get; }

    public void Configure(EntityTypeBuilder<T> b)
    {
        b.ToTable(TableName, t => t.HasCheckConstraint($"CK_{ConstraintPrefix}_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0"));
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId)
            .OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.NormalizedCode).HasMaxLength(30);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedCode }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.IsActive });
    }
}

internal sealed class IncidentTypeConfiguration : EmployeeRelationsReferenceConfiguration<IncidentType>
{
    protected override string TableName => "IncidentTypes";
    protected override string ConstraintPrefix => "IncidentTypes";
}
internal sealed class ViolationClassificationConfiguration : EmployeeRelationsReferenceConfiguration<ViolationClassification>
{
    protected override string TableName => "ViolationClassifications";
    protected override string ConstraintPrefix => "ViolationClassifications";
}
internal sealed class SeverityLevelConfiguration : EmployeeRelationsReferenceConfiguration<SeverityLevel>
{
    protected override string TableName => "SeverityLevels";
    protected override string ConstraintPrefix => "SeverityLevels";
}
internal sealed class DisciplinaryActionTypeConfiguration : EmployeeRelationsReferenceConfiguration<DisciplinaryActionType>
{
    protected override string TableName => "DisciplinaryActionTypes";
    protected override string ConstraintPrefix => "DisciplinaryActionTypes";
}
internal sealed class CaseClosureReasonConfiguration : EmployeeRelationsReferenceConfiguration<CaseClosureReason>
{
    protected override string TableName => "CaseClosureReasons";
    protected override string ConstraintPrefix => "CaseClosureReasons";
}

internal sealed class ConductPolicyConfiguration : IEntityTypeConfiguration<ConductPolicy>
{
    public void Configure(EntityTypeBuilder<ConductPolicy> b)
    {
        b.ToTable("ConductPolicies", t => t.HasCheckConstraint("CK_ConductPolicies_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0"));
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.NormalizedCode).HasMaxLength(30);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedCode }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.Status, x.EffectiveFrom });
    }
}

internal sealed class ConductPolicyVersionConfiguration : IEntityTypeConfiguration<ConductPolicyVersion>
{
    public void Configure(EntityTypeBuilder<ConductPolicyVersion> b)
    {
        b.ToTable("ConductPolicyVersions", t => t.HasCheckConstraint("CK_ConductPolicyVersions_Title", "LEN([Title]) > 0"));
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<ConductPolicy>().WithMany(x => x.Versions).HasForeignKey(x => new { x.CompanyId, x.PolicyId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.PolicyText).HasMaxLength(20000);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.PolicyId, x.Version }).IsUnique();
    }
}

internal sealed class ViolationCategoryConfiguration : IEntityTypeConfiguration<ViolationCategory>
{
    public void Configure(EntityTypeBuilder<ViolationCategory> b)
    {
        b.ToTable("ViolationCategories", t => t.HasCheckConstraint("CK_ViolationCategories_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0"));
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.NormalizedCode).HasMaxLength(30);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedCode }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.IsActive });
    }
}

internal sealed class PolicyOffenseConfiguration : IEntityTypeConfiguration<PolicyOffense>
{
    public void Configure(EntityTypeBuilder<PolicyOffense> b)
    {
        b.ToTable("PolicyOffenses", t =>
        {
            t.HasCheckConstraint("CK_PolicyOffenses_Code", "LEN([Code]) > 0 AND LEN([Name]) > 0");
            t.HasCheckConstraint("CK_PolicyOffenses_Dates", "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
        });
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<ViolationCategory>().WithMany(x => x.Offenses).HasForeignKey(x => new { x.CompanyId, x.ViolationCategoryId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.NormalizedCode).HasMaxLength(30);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedCode }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.ViolationCategoryId, x.IsActive, x.EffectiveFrom });
    }
}
