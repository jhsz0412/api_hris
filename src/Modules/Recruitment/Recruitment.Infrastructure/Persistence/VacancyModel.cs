using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal static class VacancyModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<Vacancy>(vacancy =>
        {
            vacancy.ToTable("Vacancies", table =>
            {
                table.HasCheckConstraint("CK_Vacancies_Headcount", "[Headcount] BETWEEN 1 AND 1000 AND [ReservedHeadcount] >= 0 AND [HiredHeadcount] >= 0 AND [ReservedHeadcount] + [HiredHeadcount] <= [Headcount]");
                table.HasCheckConstraint("CK_Vacancies_Window", "[OpensOn] <= [ClosesOn]");
                table.HasCheckConstraint("CK_Vacancies_Status", "[Status] BETWEEN 1 AND 6 AND ([Status] <> 4 OR [HiredHeadcount] = [Headcount])");
            });
            vacancy.HasAlternateKey(x => new { x.CompanyId, x.Id });
            vacancy.HasIndex(x => new { x.CompanyId, x.CreationKey }).IsUnique();
            vacancy.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
            vacancy.HasIndex(x => new { x.CompanyId, x.ManpowerRequestId, x.Status });
            vacancy.Property(x => x.Number).HasMaxLength(30).IsUnicode(false);
            vacancy.Property(x => x.Title).HasMaxLength(160);
            vacancy.Property(x => x.Description).HasMaxLength(6000);
            vacancy.Property(x => x.Responsibilities).HasMaxLength(4000);
            vacancy.Property(x => x.Qualifications).HasMaxLength(4000);
            vacancy.Property(x => x.Skills).HasMaxLength(2000);
            vacancy.Property(x => x.Experience).HasMaxLength(1000);
            vacancy.Property(x => x.Education).HasMaxLength(1000);
            vacancy.Property(x => x.RowVersion).IsRowVersion();
            vacancy.HasOne<ManpowerRequest>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.ManpowerRequestId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            vacancy.HasOne<RecruitmentPipeline>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.PipelineId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<JobPosting>(posting =>
        {
            posting.ToTable("JobPostings", table =>
            {
                table.HasCheckConstraint("CK_JobPostings_Audience", "[Audience] BETWEEN 1 AND 2");
                table.HasCheckConstraint("CK_JobPostings_Status", "[Status] BETWEEN 1 AND 4");
            });
            posting.HasAlternateKey(x => new { x.CompanyId, x.VacancyId, x.Id });
            posting.HasIndex(x => new { x.CompanyId, x.CreationKey }).IsUnique();
            posting.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
            posting.HasIndex(x => new { x.CompanyId, x.VacancyId, x.Audience, x.Channel }).IsUnique();
            posting.Property(x => x.Number).HasMaxLength(30).IsUnicode(false);
            posting.Property(x => x.Channel).HasMaxLength(30).IsUnicode(false);
            posting.Property(x => x.RowVersion).IsRowVersion();
            posting.HasOne<Vacancy>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.VacancyId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VacancyHistory>(history =>
        {
            history.ToTable("VacancyHistory");
            history.HasIndex(x => new { x.CompanyId, x.VacancyId, x.OccurredAtUtc });
            history.Property(x => x.Action).HasMaxLength(80);
            history.Property(x => x.Status).HasMaxLength(30);
            history.HasOne<Vacancy>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.VacancyId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            history.HasOne<JobPosting>().WithMany().HasForeignKey(x => new { x.CompanyId, x.VacancyId, Id = x.PostingId })
                .HasPrincipalKey(x => new { x.CompanyId, x.VacancyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
