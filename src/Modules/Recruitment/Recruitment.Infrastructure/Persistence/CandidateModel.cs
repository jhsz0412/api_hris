using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal static class CandidateModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<Candidate>(candidate =>
        {
            candidate.ToTable("Candidates", table =>
            {
                table.HasCheckConstraint("CK_Candidates_Disposition", "[Disposition] BETWEEN 1 AND 4 AND ([Disposition] <> 4 OR [DataDisposed] = 1) AND (([Disposition] = 3 AND [MergedIntoId] IS NOT NULL AND [MergedIntoId] <> [Id]) OR ([Disposition] <> 3 AND [MergedIntoId] IS NULL))");
                table.HasCheckConstraint("CK_Candidates_Identity", "([DataDisposed] = 1 AND [FirstName] IS NULL AND [LastName] IS NULL AND [NormalizedEmail] IS NULL AND [Email] IS NULL AND [Phone] IS NULL AND [NormalizedPhone] IS NULL AND [Address] IS NULL AND [EmployeeId] IS NULL) OR ([DataDisposed] = 0 AND [EmployeeId] IS NULL AND [FirstName] IS NOT NULL AND [LastName] IS NOT NULL AND ([NormalizedEmail] IS NOT NULL OR [NormalizedPhone] IS NOT NULL)) OR ([DataDisposed] = 0 AND [EmployeeId] IS NOT NULL AND [FirstName] IS NULL AND [LastName] IS NULL AND [NormalizedEmail] IS NULL AND [Email] IS NULL AND [Phone] IS NULL AND [Address] IS NULL)");
                table.HasCheckConstraint("CK_Candidates_TalentConsent", "[TalentCategoryId] IS NULL OR [TalentPoolConsent] = 1");
                table.HasCheckConstraint("CK_Candidates_Json", "ISJSON([BackgroundJson]) = 1 AND ISJSON([TagsJson]) = 1");
                table.HasCheckConstraint("CK_Candidates_Disposed", "[DataDisposed] = 0 OR ([RecruitmentConsent] = 0 AND [TalentPoolConsent] = 0 AND [TalentCategoryId] IS NULL)");
                table.HasCheckConstraint("CK_Candidates_VerifiedEmail", "[EmailVerifiedAtUtc] IS NULL OR ([EmployeeId] IS NULL AND [NormalizedEmail] IS NOT NULL)");
            });
            candidate.HasAlternateKey(x => new { x.CompanyId, x.Id });
            candidate.HasIndex(x => new { x.CompanyId, x.CreationKey }).IsUnique();
            candidate.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
            candidate.HasIndex(x => new { x.CompanyId, x.EmployeeId }).IsUnique().HasFilter("[EmployeeId] IS NOT NULL");
            candidate.HasIndex(x => new { x.CompanyId, x.NormalizedEmail }).HasFilter("[NormalizedEmail] IS NOT NULL");
            candidate.HasIndex(x => new { x.CompanyId, x.NormalizedPhone }).HasFilter("[NormalizedPhone] IS NOT NULL");
            candidate.HasIndex(x => new { x.CompanyId, x.Disposition, x.CreatedAtUtc });
            candidate.HasIndex(x => new { x.CompanyId, x.RetainUntil }).HasFilter("[RetainUntil] IS NOT NULL AND [LegalHold] = 0 AND [DataDisposed] = 0");
            candidate.Property(x => x.Number).HasMaxLength(30).IsUnicode(false);
            candidate.Property(x => x.FirstName).HasMaxLength(100);
            candidate.Property(x => x.LastName).HasMaxLength(100);
            candidate.Property(x => x.Email).HasMaxLength(254);
            candidate.Property(x => x.NormalizedEmail).HasMaxLength(254);
            candidate.Property(x => x.Phone).HasMaxLength(40);
            candidate.Property(x => x.NormalizedPhone).HasMaxLength(15).IsUnicode(false);
            candidate.Property(x => x.Address).HasMaxLength(600);
            candidate.Property(x => x.RowVersion).IsRowVersion();
            candidate.HasOne<Candidate>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.MergedIntoId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            candidate.HasOne<RecruitmentReference>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.SourceId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            candidate.HasOne<RecruitmentReference>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.TalentCategoryId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CandidateNote>(note =>
        {
            note.ToTable("CandidateNotes");
            note.Property(x => x.Text).HasMaxLength(2500);
            note.HasOne<Candidate>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.CandidateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CandidateEvent>(entry =>
        {
            entry.ToTable("CandidateEvents");
            entry.Property(x => x.EventType).HasMaxLength(80);
            entry.Property(x => x.NoticeVersion).HasMaxLength(80);
            entry.Property(x => x.Reason).HasMaxLength(500);
            entry.HasOne<Candidate>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.CandidateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<Candidate>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.RelatedCandidateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CandidateFile>(file =>
        {
            file.ToTable("CandidateFiles");
            file.Property(x => x.Purpose).HasMaxLength(30);
            file.Property(x => x.Name).HasMaxLength(260);
            file.Property(x => x.ContentType).HasMaxLength(150);
            file.Property(x => x.StorageKey).HasMaxLength(300).IsUnicode(false);
            file.Property(x => x.Checksum).HasMaxLength(64).IsUnicode(false);
            file.HasIndex(x => new { x.CompanyId, x.CandidateId, x.Checksum }).IsUnique();
            file.HasOne<Candidate>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.CandidateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<JobApplication>(application =>
        {
            application.ToTable("JobApplications", table => table.HasCheckConstraint("CK_JobApplications_Pipeline", "[PipelineRevision] > 0 AND ISJSON([PipelineSnapshotJson]) = 1 AND ([ScreeningJson] IS NULL OR ISJSON([ScreeningJson]) = 1) AND ([ScreeningTemplateJson] IS NULL OR ISJSON([ScreeningTemplateJson]) = 1)"));
            application.HasAlternateKey(x => new { x.CompanyId, x.Id });
            application.HasIndex(x => new { x.CompanyId, x.SubmissionKey }).IsUnique();
            application.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
            application.HasIndex(x => new { x.CompanyId, x.CandidateId, x.VacancyId }).IsUnique().HasFilter("[IsActive] = 1");
            application.Property(x => x.Number).HasMaxLength(30).IsUnicode(false);
            application.Property(x => x.RowVersion).IsRowVersion();
            application.HasOne<Candidate>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.CandidateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            application.HasOne<Candidate>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.OriginalCandidateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            application.HasOne<Vacancy>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.VacancyId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            application.HasOne<RecruitmentPipeline>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.PipelineId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            application.HasOne<JobPosting>().WithMany().HasForeignKey(x => new { x.CompanyId, x.VacancyId, Id = x.PostingId })
                .HasPrincipalKey(x => new { x.CompanyId, x.VacancyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
