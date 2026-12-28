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

internal sealed class IncidentReportConfiguration : IEntityTypeConfiguration<IncidentReport>
{
    public void Configure(EntityTypeBuilder<IncidentReport> b)
    {
        b.ToTable("IncidentReports", t =>
        {
            t.HasCheckConstraint("CK_IncidentReports_Number", "LEN([ReportNumber]) > 0");
            t.HasCheckConstraint("CK_IncidentReports_LocationDescription", "LEN([Location]) > 0 AND LEN([Description]) > 0");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.ReportNumber).HasMaxLength(50);
        b.Property(x => x.NormalizedReportNumber).HasMaxLength(50);
        b.Property(x => x.Location).HasMaxLength(300);
        b.Property(x => x.Description).HasMaxLength(10000);
        b.Property(x => x.AllegedViolations).HasMaxLength(2000);
        b.Property(x => x.EvidenceRemarks).HasMaxLength(4000);
        b.Property(x => x.Remarks).HasMaxLength(4000);
        b.Property(x => x.AssessmentRemarks).HasMaxLength(4000);
        b.Property(x => x.DismissalReason).HasMaxLength(1000);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedReportNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.Status, x.IncidentAtUtc });
    }
}

internal sealed class IncidentParticipantConfiguration : IEntityTypeConfiguration<IncidentParticipant>
{
    public void Configure(EntityTypeBuilder<IncidentParticipant> b)
    {
        b.ToTable("IncidentParticipants");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<IncidentReport>().WithMany(x => x.Participants).HasForeignKey(x => new { x.CompanyId, x.IncidentReportId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Role).HasConversion<int>();
        b.Property(x => x.Remarks).HasMaxLength(1000);
        b.HasIndex(x => new { x.CompanyId, x.IncidentReportId, x.EmployeeId, x.Role }).IsUnique();
    }
}

internal sealed class IncidentWitnessConfiguration : IEntityTypeConfiguration<IncidentWitness>
{
    public void Configure(EntityTypeBuilder<IncidentWitness> b)
    {
        b.ToTable("IncidentWitnesses");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<IncidentReport>().WithMany(x => x.Witnesses).HasForeignKey(x => new { x.CompanyId, x.IncidentReportId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.ContactDetails).HasMaxLength(500);
        b.Property(x => x.Remarks).HasMaxLength(1000);
    }
}

internal sealed class IncidentAttachmentConfiguration : IEntityTypeConfiguration<IncidentAttachment>
{
    public void Configure(EntityTypeBuilder<IncidentAttachment> b)
    {
        b.ToTable("IncidentAttachments");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<IncidentReport>().WithMany(x => x.Attachments).HasForeignKey(x => new { x.CompanyId, x.IncidentReportId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.FileName).HasMaxLength(260);
        b.Property(x => x.ContentType).HasMaxLength(200);
        b.Property(x => x.StorageKey).HasMaxLength(500);
        b.HasIndex(x => new { x.CompanyId, x.IncidentReportId, x.IsRemoved });
    }
}

internal sealed class DisciplinaryCaseConfiguration : IEntityTypeConfiguration<DisciplinaryCase>
{
    public void Configure(EntityTypeBuilder<DisciplinaryCase> b)
    {
        b.ToTable("DisciplinaryCases", t =>
        {
            t.HasCheckConstraint("CK_DisciplinaryCases_Number", "LEN([CaseNumber]) > 0");
            t.HasCheckConstraint("CK_DisciplinaryCases_Allegations", "LEN([Allegations]) > 0");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.CaseNumber).HasMaxLength(50);
        b.Property(x => x.NormalizedCaseNumber).HasMaxLength(50);
        b.Property(x => x.Allegations).HasMaxLength(10000);
        b.Property(x => x.Remarks).HasMaxLength(4000);
        b.Property(x => x.ClosureRemarks).HasMaxLength(4000);
        b.Property(x => x.Priority).HasConversion<int>();
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedCaseNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.RespondentEmployeeId, x.Status });
    }
}

internal sealed class CaseIncidentConfiguration : IEntityTypeConfiguration<CaseIncident>
{
    public void Configure(EntityTypeBuilder<CaseIncident> b)
    {
        b.ToTable("CaseIncidents");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<DisciplinaryCase>().WithMany(x => x.Incidents).HasForeignKey(x => new { x.CompanyId, x.CaseId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.CompanyId, x.CaseId, x.IncidentReportId }).IsUnique();
    }
}

internal sealed class CaseAssignmentConfiguration : IEntityTypeConfiguration<CaseAssignment>
{
    public void Configure(EntityTypeBuilder<CaseAssignment> b)
    {
        b.ToTable("CaseAssignments");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<DisciplinaryCase>().WithMany(x => x.Assignments).HasForeignKey(x => new { x.CompanyId, x.CaseId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Remarks).HasMaxLength(1000);
        b.HasIndex(x => new { x.CompanyId, x.CaseId, x.IsActive });
    }
}

internal sealed class CaseHistoryConfiguration : IEntityTypeConfiguration<CaseHistory>
{
    public void Configure(EntityTypeBuilder<CaseHistory> b)
    {
        b.ToTable("CaseHistories");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<DisciplinaryCase>().WithMany(x => x.History).HasForeignKey(x => new { x.CompanyId, x.CaseId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.EventType).HasMaxLength(100);
        b.Property(x => x.Details).HasMaxLength(4000);
        b.HasIndex(x => new { x.CompanyId, x.CaseId, x.OccurredAtUtc });
    }
}

internal sealed class NoticeToExplainConfiguration : IEntityTypeConfiguration<NoticeToExplain>
{
    public void Configure(EntityTypeBuilder<NoticeToExplain> b)
    {
        b.ToTable("NoticeToExplains", t =>
        {
            t.HasCheckConstraint("CK_NTE_Number", "LEN([NoticeNumber]) > 0");
            t.HasCheckConstraint("CK_NTE_Text", "LEN([Allegations]) > 0 AND LEN([Instructions]) > 0");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.NoticeNumber).HasMaxLength(50);
        b.Property(x => x.NormalizedNoticeNumber).HasMaxLength(50);
        b.Property(x => x.Allegations).HasMaxLength(10000);
        b.Property(x => x.Instructions).HasMaxLength(10000);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedNoticeNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.RespondentEmployeeId, x.Status, x.ResponseDeadline });
    }
}

internal sealed class NoticeServiceRecordConfiguration : IEntityTypeConfiguration<NoticeServiceRecord>
{
    public void Configure(EntityTypeBuilder<NoticeServiceRecord> b)
    {
        b.ToTable("NoticeServiceRecords");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<NoticeToExplain>().WithMany(x => x.ServiceRecords).HasForeignKey(x => new { x.CompanyId, x.NoticeId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.ServiceMethod).HasMaxLength(100);
        b.Property(x => x.ServedToName).HasMaxLength(200);
    }
}

internal sealed class EmployeeExplanationConfiguration : IEntityTypeConfiguration<EmployeeExplanation>
{
    public void Configure(EntityTypeBuilder<EmployeeExplanation> b)
    {
        b.ToTable("EmployeeExplanations");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<NoticeToExplain>().WithMany(x => x.Explanations).HasForeignKey(x => new { x.CompanyId, x.NoticeId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.ExplanationText).HasMaxLength(20000);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

internal sealed class InvestigationRecordConfiguration : IEntityTypeConfiguration<InvestigationRecord>
{
    public void Configure(EntityTypeBuilder<InvestigationRecord> b)
    {
        b.ToTable("InvestigationRecords");
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Scope).HasMaxLength(10000);
        b.Property(x => x.InterviewNotes).HasMaxLength(20000);
        b.Property(x => x.Summary).HasMaxLength(20000);
        b.Property(x => x.Recommendation).HasMaxLength(10000);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.CaseId, x.StartedDate });
    }
}

internal sealed class InvestigationFindingConfiguration : IEntityTypeConfiguration<InvestigationFinding>
{
    public void Configure(EntityTypeBuilder<InvestigationFinding> b)
    {
        b.ToTable("InvestigationFindings");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<InvestigationRecord>().WithMany(x => x.Findings).HasForeignKey(x => new { x.CompanyId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Allegation).HasMaxLength(10000);
        b.Property(x => x.Rationale).HasMaxLength(10000);
        b.Property(x => x.Status).HasConversion<int>();
    }
}

internal sealed class InvestigationEvidenceConfiguration : IEntityTypeConfiguration<InvestigationEvidence>
{
    public void Configure(EntityTypeBuilder<InvestigationEvidence> b)
    {
        b.ToTable("InvestigationEvidence");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<InvestigationRecord>().WithMany(x => x.Evidence).HasForeignKey(x => new { x.CompanyId, x.InvestigationId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.Description).HasMaxLength(4000);
        b.Property(x => x.StorageKey).HasMaxLength(500);
    }
}

internal sealed class NoticeOfDecisionConfiguration : IEntityTypeConfiguration<NoticeOfDecision>
{
    public void Configure(EntityTypeBuilder<NoticeOfDecision> b)
    {
        b.ToTable("NoticesOfDecision", t =>
        {
            t.HasCheckConstraint("CK_NOD_Number", "LEN([DecisionNumber]) > 0");
            t.HasCheckConstraint("CK_NOD_Text", "LEN([DecisionText]) > 0");
        });
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.DecisionNumber).HasMaxLength(50);
        b.Property(x => x.NormalizedDecisionNumber).HasMaxLength(50);
        b.Property(x => x.DecisionText).HasMaxLength(20000);
        b.Property(x => x.OutcomeRemarks).HasMaxLength(4000);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.NormalizedDecisionNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.CaseId, x.Status });
    }
}

internal sealed class DisciplinaryActionConfiguration : IEntityTypeConfiguration<DisciplinaryAction>
{
    public void Configure(EntityTypeBuilder<DisciplinaryAction> b)
    {
        b.ToTable("DisciplinaryActions", t =>
        {
            t.HasCheckConstraint("CK_DisciplinaryActions_Number", "LEN([ActionNumber]) > 0");
            t.HasCheckConstraint("CK_DisciplinaryActions_Reason", "LEN([Reason]) > 0");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.CompanyId, x.Id });
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.ActionNumber).HasMaxLength(50);
        b.Property(x => x.Reason).HasMaxLength(4000);
        b.Property(x => x.ExecutionNotes).HasMaxLength(4000);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.CompanyId, x.ActionNumber }).IsUnique();
        b.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Status, x.EffectiveDate });
    }
}

internal sealed class DisciplinaryActionHistoryConfiguration : IEntityTypeConfiguration<DisciplinaryActionHistory>
{
    public void Configure(EntityTypeBuilder<DisciplinaryActionHistory> b)
    {
        b.ToTable("DisciplinaryActionHistories");
        b.HasKey(x => x.Id);
        b.HasOne<EmployeeRelationsCompanyReference>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<DisciplinaryAction>().WithMany(x => x.History).HasForeignKey(x => new { x.CompanyId, x.ActionId })
            .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.EventType).HasMaxLength(100);
        b.Property(x => x.Details).HasMaxLength(4000);
        b.HasIndex(x => new { x.CompanyId, x.ActionId, x.OccurredAtUtc });
    }
}
