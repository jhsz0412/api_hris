using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal static class ApplicationPipelineModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<ApplicationActivity>(activity =>
        {
            activity.ToTable("ApplicationActivities");
            activity.HasKey(x => x.Id);
            activity.HasIndex(x => new { x.CompanyId, x.ApplicationId, x.OccurredAtUtc });
            activity.Property(x => x.Action).HasMaxLength(80);
            activity.Property(x => x.Note).HasMaxLength(1800);
            activity.HasOne<JobApplication>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, Id = x.ApplicationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VacancyScreening>(screening =>
        {
            screening.ToTable("VacancyScreenings", table =>
            {
                table.HasCheckConstraint("CK_VacancyScreenings_Json",
                    "ISJSON([QuestionsJson]) = 1 AND ISJSON([CriteriaJson]) = 1");
                table.HasCheckConstraint("CK_VacancyScreenings_TargetDays",
                    "[StageTargetDays] BETWEEN 1 AND 365");
            });
            screening.HasKey(x => new { x.CompanyId, x.VacancyId });
            screening.HasIndex(x => new { x.CompanyId, x.VacancyId }).IsUnique();
            screening.Property(x => x.RowVersion).IsRowVersion();
            screening.HasOne<Vacancy>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, Id = x.VacancyId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
