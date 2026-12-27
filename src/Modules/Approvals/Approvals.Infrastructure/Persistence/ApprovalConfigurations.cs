using Approvals.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Approvals.Infrastructure.Persistence;

internal sealed class ApprovalApplicationTypeConfiguration : IEntityTypeConfiguration<ApprovalApplicationType>
{
    public void Configure(EntityTypeBuilder<ApprovalApplicationType> b)
    {
        b.ToTable("ApplicationTypes");
        b.Property(x => x.Code).HasMaxLength(50).IsUnicode(false);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.OwningModule).HasMaxLength(100);
        b.HasIndex(x => x.Code).IsUnique();
        b.HasData(ApprovalApplicationType.Registered);
    }
}

internal sealed class ApprovalWorkflowConfiguration : IEntityTypeConfiguration<ApprovalWorkflow>,
    IEntityTypeConfiguration<ApprovalWorkflowLevel>, IEntityTypeConfiguration<ApprovalWorkflowApprover>,
    IEntityTypeConfiguration<ApprovalWorkflowCoverage>
{
    public void Configure(EntityTypeBuilder<ApprovalWorkflow> b)
    {
        b.ToTable("Workflows", t =>
        {
            t.HasCheckConstraint("CK_Workflows_EffectiveDates", "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
            t.HasCheckConstraint("CK_Workflows_Limits", "[Version] > 0 AND [MaximumLevels] > 0");
            t.HasCheckConstraint("CK_Workflows_Archived", "[IsArchived] = 0 OR [IsActive] = 0");
            t.HasCheckConstraint("CK_Workflows_Modes", "[ApprovalMode] IN ('Sequential', 'Parallel') AND [CoverageMode] IN ('Employees', 'Departments', 'AllEmployees')");
        });
        b.HasCompany();
        b.Property(x => x.Code).HasMaxLength(50);
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.ApprovalMode).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CoverageMode).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.CreatedAtUtc).IsUtc();
        b.Property(x => x.UpdatedAtUtc).IsUtc();
        b.HasOne<ApprovalApplicationType>().WithMany().HasForeignKey(x => x.ApplicationTypeId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.CompanyId, x.ApplicationTypeId, x.Code, x.Version }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.WorkflowKey, x.Version }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.ApplicationTypeId, x.IsActive, x.EffectiveFrom });
        b.HasMany(x => x.Levels).WithOne()
            .HasForeignKey(x => new { x.CompanyId, x.WorkflowId }).HasPrincipalKey(x => new { x.CompanyId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);
        b.HasMany(x => x.Coverage).WithOne()
            .HasForeignKey(x => new { x.CompanyId, x.WorkflowId, x.CoverageMode })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id, x.CoverageMode }).OnDelete(DeleteBehavior.NoAction);
    }

    public void Configure(EntityTypeBuilder<ApprovalWorkflowLevel> b)
    {
        b.ToTable("WorkflowLevels", t =>
        {
            t.HasCheckConstraint("CK_WorkflowLevels_LevelNumber", "[LevelNumber] > 0");
            t.HasCheckConstraint("CK_WorkflowLevels_CompletionRule", "[CompletionRule] IN ('AnyOne', 'AllRequired')");
        });
        b.HasCompany();
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.CompletionRule).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.CompanyId, x.WorkflowId, x.LevelNumber }).IsUnique();
        b.HasMany(x => x.Approvers).WithOne()
            .HasForeignKey(x => new { x.CompanyId, x.WorkflowLevelId }).HasPrincipalKey(x => new { x.CompanyId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }

    public void Configure(EntityTypeBuilder<ApprovalWorkflowApprover> b)
    {
        b.ToTable("WorkflowApprovers");
        b.HasCompany();
        b.HasEmployment(nameof(ApprovalWorkflowApprover.ApproverEmployeeId));
        b.HasIndex(x => new { x.CompanyId, x.WorkflowLevelId, x.ApproverEmployeeId }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<ApprovalWorkflowCoverage> b)
    {
        b.ToTable("WorkflowCoverage", t => t.HasCheckConstraint("CK_WorkflowCoverage_Shape",
            "([CoverageMode] = 'Employees' AND [EmployeeId] IS NOT NULL AND [DepartmentId] IS NULL) OR " +
            "([CoverageMode] = 'Departments' AND [DepartmentId] IS NOT NULL AND [EmployeeId] IS NULL)"));
        b.HasCompany();
        b.Property(x => x.CoverageMode).HasConversion<string>().HasMaxLength(20);
        b.HasEmployment(nameof(ApprovalWorkflowCoverage.EmployeeId));
        b.HasOne<ApprovalDepartmentReference>().WithMany().HasForeignKey(x => new { x.CompanyId, x.DepartmentId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.CompanyId, x.WorkflowId, x.EmployeeId }).IsUnique().HasFilter("[EmployeeId] IS NOT NULL");
        b.HasIndex(x => new { x.CompanyId, x.WorkflowId, x.DepartmentId }).IsUnique().HasFilter("[DepartmentId] IS NOT NULL");
    }
}

internal sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequest>,
    IEntityTypeConfiguration<ApprovalRequestLevel>, IEntityTypeConfiguration<ApprovalTask>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> b)
    {
        b.ToTable("Requests", t =>
        {
            t.HasCheckConstraint("CK_Requests_Completion",
                "([Status] = 'Pending' AND [CompletedAtUtc] IS NULL) OR " +
                "([Status] IN ('Approved', 'Rejected', 'Cancelled') AND [CompletedAtUtc] IS NOT NULL AND [CompletedAtUtc] >= [SubmittedAtUtc])");
            t.HasCheckConstraint("CK_Requests_DecisionCount", "[DecisionCount] >= 0");
            t.HasCheckConstraint("CK_Requests_Mode", "[ApprovalModeSnapshot] IN ('Sequential', 'Parallel')");
        });
        b.HasCompany();
        b.HasEmployment(nameof(ApprovalRequest.ApplicantEmployeeId));
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.ApprovalModeSnapshot).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.SubmittedAtUtc).IsUtc();
        b.Property(x => x.CompletedAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.SubmissionKey }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.ApplicationTypeId, x.SourceRecordId, x.SubmittedAtUtc });
        b.HasOne<ApprovalWorkflow>().WithMany()
            .HasForeignKey(x => new { x.CompanyId, x.WorkflowId, x.ApplicationTypeId, x.WorkflowVersion })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id, x.ApplicationTypeId, x.Version }).OnDelete(DeleteBehavior.NoAction);
        b.HasMany(x => x.Levels).WithOne()
            .HasForeignKey(x => new { x.CompanyId, x.RequestId }).HasPrincipalKey(x => new { x.CompanyId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }

    public void Configure(EntityTypeBuilder<ApprovalRequestLevel> b)
    {
        b.ToTable("RequestLevels", t =>
        {
            t.HasCheckConstraint("CK_RequestLevels_LevelNumber", "[LevelNumber] > 0");
            t.HasCheckConstraint("CK_RequestLevels_CompletionRule", "[CompletionRuleSnapshot] IN ('AnyOne', 'AllRequired')");
            t.HasCheckConstraint("CK_RequestLevels_Status", "[Status] IN ('Waiting', 'Active', 'Approved', 'Rejected', 'Closed')");
        });
        b.HasCompany();
        b.Property(x => x.NameSnapshot).HasMaxLength(150);
        b.Property(x => x.CompletionRuleSnapshot).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.CompanyId, x.RequestId, x.LevelNumber }).IsUnique();
        b.HasMany(x => x.Tasks).WithOne()
            .HasForeignKey(x => new { x.CompanyId, x.RequestLevelId }).HasPrincipalKey(x => new { x.CompanyId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);
    }

    public void Configure(EntityTypeBuilder<ApprovalTask> b)
    {
        b.ToTable("Tasks", t => t.HasCheckConstraint("CK_Tasks_Decision",
            "([Status] IN ('Waiting', 'Pending', 'Closed') AND [DecisionAtUtc] IS NULL AND [Comment] IS NULL) OR " +
            "([Status] IN ('Approved', 'Rejected') AND [DecisionAtUtc] IS NOT NULL)"));
        b.HasCompany();
        b.HasEmployment(nameof(ApprovalTask.ApproverEmployeeId));
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.DecisionAtUtc).IsUtc();
        b.Property(x => x.Comment).HasMaxLength(1000);
        b.HasIndex(x => new { x.CompanyId, x.RequestLevelId, x.ApproverEmployeeId }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.ApproverEmployeeId, x.Status });
    }
}

internal sealed class ApprovalHistoryConfiguration : IEntityTypeConfiguration<ApprovalAuditEvent>,
    IEntityTypeConfiguration<ApprovalOutboxMessage>
{
    public void Configure(EntityTypeBuilder<ApprovalAuditEvent> b)
    {
        b.ToTable("AuditEvents", t => t.HasCheckConstraint("CK_AuditEvents_LevelNumber", "[LevelNumber] IS NULL OR [LevelNumber] > 0"));
        b.HasCompany();
        b.HasEmployment(nameof(ApprovalAuditEvent.ActorEmployeeId));
        b.Property(x => x.EventType).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.OccurredAtUtc).IsUtc();
        b.HasIndex(x => new { x.CompanyId, x.CorrelationId, x.OccurredAtUtc });
        b.HasOne<ApprovalWorkflow>().WithMany().HasForeignKey(x => new { x.CompanyId, x.WorkflowId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<ApprovalRequest>().WithMany().HasForeignKey(x => new { x.CompanyId, x.RequestId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<ApprovalTask>().WithMany().HasForeignKey(x => new { x.CompanyId, x.TaskId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
    }

    public void Configure(EntityTypeBuilder<ApprovalOutboxMessage> b)
    {
        b.ToTable("OutboxMessages", t => t.HasCheckConstraint("CK_OutboxMessages_Outcome",
            "[EventType] IN ('RequestApproved', 'RequestRejected', 'RequestCancelled') AND [AttemptCount] >= 0 AND ISJSON([Payload]) = 1"));
        b.HasCompany();
        b.Property(x => x.EventType).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.OccurredAtUtc).IsUtc();
        b.Property(x => x.ProcessedAtUtc).IsUtc();
        b.Property(x => x.NextAttemptAtUtc).IsUtc();
        b.Property(x => x.LeaseUntilUtc).IsUtc();
        b.HasOne<ApprovalRequest>().WithMany().HasForeignKey(x => new { x.CompanyId, x.RequestId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.CompanyId, x.RequestId }).IsUnique();
        b.HasIndex(x => new { x.NextAttemptAtUtc, x.OccurredAtUtc }).HasFilter("[ProcessedAtUtc] IS NULL");
    }
}
