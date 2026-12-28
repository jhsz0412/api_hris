using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal static class InterviewModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<Interview>(interview =>
        {
            interview.ToTable("Interviews", table =>
            {
                table.HasCheckConstraint("CK_Interviews_Round", "[Round] BETWEEN 1 AND 10");
                table.HasCheckConstraint("CK_Interviews_Time", "[EndsAtUtc] > [StartsAtUtc]");
                table.HasCheckConstraint("CK_Interviews_Status", "[Status] BETWEEN 1 AND 4 AND [CandidateConfirmation] BETWEEN 1 AND 3 AND [Attendance] BETWEEN 1 AND 3");
                table.HasCheckConstraint("CK_Interviews_Schedule",
                    "([Location] IS NOT NULL AND [MeetingUrl] IS NULL) OR ([Location] IS NULL AND [MeetingUrl] IS NOT NULL)");
                table.HasCheckConstraint("CK_Interviews_Scorecard", "[ScorecardJson] IS NULL OR ISJSON([ScorecardJson]) = 1");
            });
            interview.HasAlternateKey(x => new { x.CompanyId, x.Id });
            interview.HasIndex(x => new { x.CompanyId, x.ApplicationId, x.Round }).IsUnique();
            interview.HasIndex(x => new { x.CompanyId, x.StartsAtUtc, x.EndsAtUtc });
            interview.Property(x => x.TimeZoneId).HasMaxLength(100);
            interview.Property(x => x.Location).HasMaxLength(300);
            interview.Property(x => x.MeetingUrl).HasMaxLength(1000);
            interview.Property(x => x.Instructions).HasMaxLength(2000);
            interview.Property(x => x.RowVersion).IsRowVersion();
            interview.HasOne<JobApplication>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.ApplicationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            interview.HasOne<RecruitmentReference>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, Id = x.TypeId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InterviewParticipant>(participant =>
        {
            participant.ToTable("InterviewParticipants");
            participant.HasKey(x => new { x.CompanyId, x.InterviewId, x.EmployeeId });
            participant.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.InterviewId });
            participant.HasOne<Interview>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.InterviewId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InterviewHistory>(history =>
        {
            history.ToTable("InterviewHistory");
            history.Property(x => x.Action).HasMaxLength(80);
            history.Property(x => x.Note).HasMaxLength(500);
            history.HasIndex(x => new { x.CompanyId, x.InterviewId, x.OccurredAtUtc });
            history.HasOne<Interview>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.InterviewId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InterviewScorecardTemplate>(template =>
        {
            template.ToTable("InterviewScorecardTemplates", table =>
                table.HasCheckConstraint("CK_InterviewScorecardTemplates_Competencies", "ISJSON([CompetenciesJson]) = 1"));
            template.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
            template.Property(x => x.Name).HasMaxLength(100);
            template.Property(x => x.RowVersion).IsRowVersion();
            template.HasOne<RecruitmentReference>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, Id = x.TypeId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InterviewEvaluation>(evaluation =>
        {
            evaluation.ToTable("InterviewEvaluations", table =>
            {
                table.HasCheckConstraint("CK_InterviewEvaluations_Json",
                    "ISJSON([ScorecardJson]) = 1 AND ISJSON([RatingsJson]) = 1");
                table.HasCheckConstraint("CK_InterviewEvaluations_Status",
                    "[Status] BETWEEN 1 AND 2 AND ([Recommendation] IS NULL OR [Recommendation] BETWEEN 1 AND 5)");
            });
            evaluation.HasAlternateKey(x => new { x.CompanyId, x.Id });
            evaluation.HasIndex(x => new { x.CompanyId, x.InterviewId, x.EvaluatorEmployeeId }).IsUnique();
            evaluation.Property(x => x.RowVersion).IsRowVersion();
            evaluation.Property(x => x.Summary).HasMaxLength(2000);
            evaluation.HasOne<Interview>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.InterviewId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
