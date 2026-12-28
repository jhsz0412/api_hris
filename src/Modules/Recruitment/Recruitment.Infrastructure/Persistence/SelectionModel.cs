using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal static class SelectionModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<CandidateSelection>(selection =>
        {
            selection.ToTable("CandidateSelections", table =>
            {
                table.HasCheckConstraint("CK_CandidateSelections_Role", "[Role] BETWEEN 1 AND 2");
                table.HasCheckConstraint("CK_CandidateSelections_Recommendations",
                    "[RecruiterRecommendation] BETWEEN 1 AND 3 AND [HiringManagerRecommendation] BETWEEN 1 AND 3");
                table.HasCheckConstraint("CK_CandidateSelections_Status", "[Status] BETWEEN 1 AND 7");
                table.HasCheckConstraint("CK_CandidateSelections_Compensation",
                    "([ProposedCompensation] IS NULL AND [Currency] IS NULL) OR ([ProposedCompensation] BETWEEN 0 AND 9999999999999999.99 AND [Currency] IS NOT NULL)");
                table.HasCheckConstraint("CK_CandidateSelections_Approval",
                    "([Status] <> 3 OR ([Role] = 1 AND [SubmissionKey] IS NOT NULL AND [ApplicantEmployeeId] IS NOT NULL)) AND " +
                    "([Status] <> 4 OR ([Role] = 1 AND [CompletedAtUtc] IS NOT NULL)) AND " +
                    "([Status] <> 2 OR [Role] = 2)");
            });
            selection.HasAlternateKey(item => new { item.CompanyId, item.Id });
            selection.HasIndex(item => new { item.CompanyId, item.ApplicationId }).IsUnique();
            selection.HasIndex(item => new { item.CompanyId, item.SubmissionKey }).IsUnique()
                .HasFilter("[SubmissionKey] IS NOT NULL");
            selection.HasIndex(item => new { item.Status, item.NextAttemptUtc }).HasFilter("[NextAttemptUtc] IS NOT NULL");
            selection.Property(item => item.Justification).HasMaxLength(3000);
            selection.Property(item => item.Currency).HasMaxLength(3).IsUnicode(false);
            selection.Property(item => item.LastApprovalError).HasMaxLength(500);
            selection.Property(item => item.ProposedCompensation).HasPrecision(18, 2);
            selection.Property(item => item.RowVersion).IsRowVersion();
            selection.HasOne<JobApplication>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.ApplicationId })
                .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CandidateSelectionHistory>(history =>
        {
            history.ToTable("CandidateSelectionHistory");
            history.HasKey(item => item.Id);
            history.HasIndex(item => new { item.CompanyId, item.SelectionId, item.OccurredAtUtc });
            history.Property(item => item.Action).HasMaxLength(80);
            history.Property(item => item.Justification).HasMaxLength(3000);
            history.Property(item => item.Currency).HasMaxLength(3).IsUnicode(false);
            history.Property(item => item.Note).HasMaxLength(500);
            history.Property(item => item.ProposedCompensation).HasPrecision(18, 2);
            history.HasOne<CandidateSelection>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.SelectionId })
                .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CandidateSelectionOutcomeReceipt>(receipt =>
        {
            receipt.ToTable("CandidateSelectionApprovalReceipts");
            receipt.HasKey(item => new { item.CompanyId, item.EventId });
            receipt.HasOne<CandidateSelection>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, Id = item.SelectionId })
                .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
