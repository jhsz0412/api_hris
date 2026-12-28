using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Infrastructure.Persistence;

// Organization owns the Companies table. This model uses only the key required by its foreign keys.
internal sealed class PersonnelCompanyReference
{
    public Guid Id { get; set; }
    public string TimeZone { get; set; } = "Asia/Manila";
}

internal sealed class PersonnelCompanyReferenceConfiguration : IEntityTypeConfiguration<PersonnelCompanyReference>
{
    public void Configure(EntityTypeBuilder<PersonnelCompanyReference> b) =>
        b.ToTable("Companies", "Organization", table => table.ExcludeFromMigrations());
}

// Organization owns the Employees table. This model uses only the keys required by its foreign keys.
internal sealed class PersonnelEmployeeReference
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
}

internal sealed class PersonnelEmployeeReferenceConfiguration : IEntityTypeConfiguration<PersonnelEmployeeReference>
{
    public void Configure(EntityTypeBuilder<PersonnelEmployeeReference> b)
    {
        b.ToTable("Employees", "Organization", table => table.ExcludeFromMigrations());
        b.HasKey(x => new { x.CompanyId, x.Id });
    }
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

internal sealed class EmploymentContractConfiguration : IEntityTypeConfiguration<EmploymentContract>
{
    public void Configure(EntityTypeBuilder<EmploymentContract> b)
    {
        b.ToTable("EmploymentContracts", t =>
        {
            t.HasCheckConstraint("CK_EmploymentContracts_ContractNumber", "LEN([ContractNumber]) > 0");
            t.HasCheckConstraint("CK_EmploymentContracts_Dates",
                "([EndDate] IS NULL OR [EndDate] >= [StartDate]) AND " +
                "(([ProbationStartDate] IS NULL AND [ProbationEndDate] IS NULL) OR " +
                "([ProbationStartDate] IS NOT NULL AND [ProbationEndDate] IS NOT NULL AND " +
                "[ProbationStartDate] >= [StartDate] AND [ProbationEndDate] >= [ProbationStartDate] AND " +
                "([EndDate] IS NULL OR [ProbationEndDate] <= [EndDate])))");
        });
        b.HasKey(x => x.Id);
        b.HasOne<PersonnelCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId)
            .OnDelete(DeleteBehavior.NoAction);
        b.HasOne<ContractType>().WithMany().HasForeignKey(x => new { x.CompanyId, x.ContractTypeId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<PersonnelEmployeeReference>().WithMany().HasForeignKey(x => new { x.CompanyId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.ContractNumber).HasMaxLength(50);
        b.Property(x => x.NormalizedContractNumber).HasMaxLength(50);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.JobTitle).HasMaxLength(200);
        b.Property(x => x.Terms).HasMaxLength(10000);
        b.Property(x => x.Remarks).HasMaxLength(2000);
        b.HasOne<PersonnelDepartmentReference>().WithMany().HasForeignKey(x => new { x.CompanyId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<PersonnelPositionReference>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PositionId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<EmploymentContract>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PreviousContractId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.IsPrimary, x.StartDate, x.EndDate });
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.Kind).HasConversion<int>();
        b.Property(x => x.TerminationReason).HasMaxLength(1000);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedContractNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId });
        b.HasIndex(x => new { x.CompanyId, x.ContractTypeId });
        b.HasIndex(x => new { x.CompanyId, x.Status });
    }
}

internal sealed class ContractApprovalReceiptConfiguration : IEntityTypeConfiguration<ContractApprovalReceipt>
{
    public void Configure(EntityTypeBuilder<ContractApprovalReceipt> b)
    {
        b.ToTable("ContractApprovalReceipts");
        b.HasKey(x => x.EventId);
        b.HasIndex(x => new { x.CompanyId, x.ContractId, x.SubmissionKey, x.RequestId });
        b.HasOne<EmploymentContract>().WithMany().HasForeignKey(x => new { x.CompanyId, x.ContractId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class PersonnelDepartmentReference
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
}

internal sealed class PersonnelPositionReference
{
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
}

internal sealed class PersonnelDepartmentReferenceConfiguration : IEntityTypeConfiguration<PersonnelDepartmentReference>
{
    public void Configure(EntityTypeBuilder<PersonnelDepartmentReference> b)
    {
        b.ToTable("Departments", "Organization", table => table.ExcludeFromMigrations());
        b.HasKey(x => new { x.CompanyId, x.Id });
    }
}

internal sealed class PersonnelPositionReferenceConfiguration : IEntityTypeConfiguration<PersonnelPositionReference>
{
    public void Configure(EntityTypeBuilder<PersonnelPositionReference> b)
    {
        b.ToTable("Positions", "Organization", table => table.ExcludeFromMigrations());
        b.HasKey(x => new { x.CompanyId, x.Id });
    }
}

internal static class PersonnelMappings
{
    internal static void IsUtc(this PropertyBuilder<DateTime> property) =>
        property.HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    internal static void IsUtc(this PropertyBuilder<DateTime?> property) =>
        property.HasConversion<DateTime>(value => value!.Value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}

internal sealed class EmploymentContractVersionConfiguration : IEntityTypeConfiguration<EmploymentContractVersion>
{
    public void Configure(EntityTypeBuilder<EmploymentContractVersion> b)
    {
        b.ToTable("EmploymentContractVersions");
        b.HasKey(x => x.Id);
        b.HasOne<EmploymentContract>().WithMany().HasForeignKey(x => new { x.CompanyId, x.ContractId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.CompanyId, x.ContractId, x.Version }).IsUnique();
        b.Property(x => x.RecordedAtUtc).IsUtc();
    }
}

internal sealed class EmploymentContractAttachmentConfiguration : IEntityTypeConfiguration<EmploymentContractAttachment>
{
    public void Configure(EntityTypeBuilder<EmploymentContractAttachment> b)
    {
        b.ToTable("EmploymentContractAttachments");
        b.HasKey(x => x.Id);
        b.HasOne<EmploymentContract>().WithMany().HasForeignKey(x => new { x.CompanyId, x.ContractId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.CompanyId, x.StorageKey }).IsUnique();
        b.Property(x => x.StorageKey).HasMaxLength(500);
        b.Property(x => x.FileName).HasMaxLength(255);
        b.Property(x => x.ContentType).HasMaxLength(150);
        b.Property(x => x.UploadedAtUtc).IsUtc();
    }
}

internal sealed class EmployeeMovementConfiguration : IEntityTypeConfiguration<EmployeeMovement>
{
    public void Configure(EntityTypeBuilder<EmployeeMovement> b)
    {
        b.ToTable("EmployeeMovements", t =>
        {
            t.HasCheckConstraint("CK_EmployeeMovements_MovementNumber_NotEmpty", "LEN(LTRIM(RTRIM([MovementNumber]))) > 0");
            t.HasCheckConstraint("CK_EmployeeMovements_DateRange", "[EndDate] IS NULL OR [EndDate] >= [EffectiveDate]");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.Property(x => x.MovementNumber).HasMaxLength(50);
        b.Property(x => x.NormalizedMovementNumber).HasMaxLength(50);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.Remarks).HasMaxLength(2000);
        b.Property(x => x.DestinationSetupNotes).HasMaxLength(1000);
        b.Property(x => x.FailureReason).HasMaxLength(1000);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.Property(x => x.SubmittedAtUtc).IsUtc();
        b.Property(x => x.ApprovedAtUtc).IsUtc();
        b.Property(x => x.ExecutedAtUtc).IsUtc();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedMovementNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId });
        b.HasIndex(x => new { x.CompanyId, x.Status });
        b.HasIndex(x => new { x.CompanyId, x.EffectiveDate });
        b.HasOne<PersonnelCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<PersonnelCompanyReference>().WithMany().HasForeignKey(x => x.TargetCompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<EmployeeMovementType>().WithMany().HasForeignKey(x => new { x.CompanyId, x.MovementTypeId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<PersonnelEmployeeReference>().WithMany().HasForeignKey(x => new { x.CompanyId, x.EmployeeId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasMany(x => x.Changes).WithOne().HasForeignKey(x => new { x.CompanyId, x.MovementId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasMany(x => x.Attachments).WithOne().HasForeignKey(x => new { x.CompanyId, x.MovementId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class EmployeeMovementChangeConfiguration : IEntityTypeConfiguration<EmployeeMovementChange>
{
    public void Configure(EntityTypeBuilder<EmployeeMovementChange> b)
    {
        b.ToTable("EmployeeMovementChanges");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.AttributeCode).HasMaxLength(50);
        b.Property(x => x.PreviousValueText).HasMaxLength(200);
        b.Property(x => x.PreviousDisplay).HasMaxLength(200);
        b.Property(x => x.NewValueText).HasMaxLength(200);
        b.Property(x => x.NewDisplay).HasMaxLength(200);
        b.HasIndex(x => new { x.CompanyId, x.MovementId, x.AttributeCode }).IsUnique();
    }
}

internal sealed class EmployeeMovementAttachmentConfiguration : IEntityTypeConfiguration<EmployeeMovementAttachment>
{
    public void Configure(EntityTypeBuilder<EmployeeMovementAttachment> b)
    {
        b.ToTable("EmployeeMovementAttachments");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.CompanyId, x.StorageKey }).IsUnique();
        b.Property(x => x.StorageKey).HasMaxLength(500);
        b.Property(x => x.FileName).HasMaxLength(255);
        b.Property(x => x.ContentType).HasMaxLength(150);
        b.Property(x => x.UploadedAtUtc).IsUtc();
    }
}

internal sealed class MovementApprovalReceiptConfiguration : IEntityTypeConfiguration<MovementApprovalReceipt>
{
    public void Configure(EntityTypeBuilder<MovementApprovalReceipt> b)
    {
        b.ToTable("MovementApprovalReceipts");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.CompanyId, x.EventId }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.MovementId });
        b.Property(x => x.AppliedAtUtc).IsUtc();
    }
}
