using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal static class AssessmentModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<CandidateAssessment>(assessment =>
        {
            assessment.ToTable("CandidateAssessments", table =>
            {
                table.HasCheckConstraint("CK_CandidateAssessments_Status", "[Status] BETWEEN 1 AND 5");
                table.HasCheckConstraint("CK_CandidateAssessments_Scores",
                    "(([MaximumScore] IS NULL AND [PassingScore] IS NULL AND [Score] IS NULL) OR ([MaximumScore] >= 0 AND [PassingScore] BETWEEN 0 AND [MaximumScore] AND ([Score] IS NULL OR [Score] BETWEEN 0 AND [MaximumScore])))");
                table.HasCheckConstraint("CK_CandidateAssessments_Completion",
                    "([Status] IN (1, 5) AND [CompletedAtUtc] IS NULL) OR ([Status] IN (2, 3, 4) AND [CompletedAtUtc] IS NOT NULL)");
            });
            assessment.HasAlternateKey(x => new { x.CompanyId, x.Id });
            assessment.HasIndex(x => new { x.CompanyId, x.ApplicationId, x.Status, x.DueOn });
            assessment.Property(x => x.Instructions).HasMaxLength(2000);
            assessment.Property(x => x.Remarks).HasMaxLength(2000);
            assessment.Property(x => x.MaximumScore).HasPrecision(12, 2);
            assessment.Property(x => x.PassingScore).HasPrecision(12, 2);
            assessment.Property(x => x.Score).HasPrecision(12, 2);
            assessment.Property(x => x.RowVersion).IsRowVersion();
            assessment.HasOne<JobApplication>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.ApplicationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            assessment.HasOne<RecruitmentReference>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, Id = x.TypeId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CandidateAssessmentAttachment>(attachment =>
        {
            attachment.ToTable("CandidateAssessmentAttachments");
            ConfigureAttachment(attachment);
            attachment.HasOne<CandidateAssessment>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, Id = x.AssessmentId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CandidateVerification>(verification =>
        {
            verification.ToTable("CandidateVerifications", table =>
            {
                table.HasCheckConstraint("CK_CandidateVerifications_Status", "[Status] BETWEEN 1 AND 5");
                table.HasCheckConstraint("CK_CandidateVerifications_Consent",
                    "([Status] IN (1, 5) OR ([ConsentObtainedAtUtc] IS NOT NULL AND [ConsentRecordedByUserId] IS NOT NULL AND [ConsentEvidence] IS NOT NULL))");
                table.HasCheckConstraint("CK_CandidateVerifications_Dates",
                    "([Status] = 1 AND [StartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 2 AND [StartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NULL) OR ([Status] IN (3, 4) AND [StartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL) OR ([Status] = 5)");
            });
            verification.HasAlternateKey(x => new { x.CompanyId, x.Id });
            verification.HasIndex(x => new { x.CompanyId, x.ApplicationId, x.TypeId }).IsUnique();
            verification.Property(x => x.ConsentEvidence).HasMaxLength(500);
            verification.Property(x => x.Findings).HasMaxLength(3000);
            verification.Property(x => x.RowVersion).IsRowVersion();
            verification.HasOne<JobApplication>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.ApplicationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            verification.HasOne<RecruitmentReference>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, Id = x.TypeId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CandidateVerificationAttachment>(attachment =>
        {
            attachment.ToTable("CandidateVerificationAttachments");
            ConfigureAttachment(attachment);
            attachment.HasOne<CandidateVerification>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, Id = x.VerificationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureAttachment<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> attachment)
        where T : class
    {
        attachment.HasKey("Id");
        attachment.HasIndex("CompanyId", "CandidateId", "Checksum").IsUnique();
        attachment.Property<string>("Name").HasMaxLength(260);
        attachment.Property<string>("ContentType").HasMaxLength(150);
        attachment.Property<string>("StorageKey").HasMaxLength(300).IsUnicode(false);
        attachment.Property<string>("Checksum").HasMaxLength(64).IsUnicode(false);
        attachment.Property<long>("Size");
        attachment.HasOne<Candidate>().WithMany()
            .HasForeignKey("CompanyId", "CandidateId")
            .HasPrincipalKey(nameof(Candidate.CompanyId), nameof(Candidate.Id)).OnDelete(DeleteBehavior.Restrict);
    }
}
