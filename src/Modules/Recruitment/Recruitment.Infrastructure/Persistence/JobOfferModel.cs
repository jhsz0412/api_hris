using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal static class JobOfferModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<JobOffer>(offer =>
        {
            offer.ToTable("JobOffers", table =>
            {
                table.HasCheckConstraint("CK_JobOffers_Status", "[Status] BETWEEN 1 AND 9");
                table.HasCheckConstraint("CK_JobOffers_Terms", "[Version] >= 1 AND [Compensation] >= 0 AND [ValidThrough] >= [ProposedStartDate]");
            });
            offer.HasAlternateKey(item => new { item.CompanyId, item.Id });
            offer.HasIndex(item => new { item.CompanyId, item.ApplicationId, item.Version }).IsUnique();
            offer.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique();
            offer.HasIndex(item => new { item.CompanyId, item.ApplicationId, item.Status });
            offer.HasIndex(item => item.NextAttemptUtc).HasFilter("[NextAttemptUtc] IS NOT NULL");
            offer.Property(item => item.Number).HasMaxLength(30).IsUnicode(false);
            offer.Property(item => item.Currency).HasMaxLength(3).IsUnicode(false);
            offer.Property(item => item.BenefitsSummary).HasMaxLength(3000);
            offer.Property(item => item.Terms).HasMaxLength(5000);
            offer.Property(item => item.DocumentStorageKey).HasMaxLength(300);
            offer.Property(item => item.DocumentChecksum).HasMaxLength(64).IsUnicode(false);
            offer.Property(item => item.LastApprovalError).HasMaxLength(500);
            offer.Property(item => item.Compensation).HasPrecision(18, 2);
            offer.Property(item => item.RowVersion).IsRowVersion();
            offer.HasOne<JobApplication>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.ApplicationId })
                .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            offer.HasOne<Candidate>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.CandidateId })
                .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            offer.HasOne<Vacancy>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.VacancyId })
                .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<JobOfferHistory>(history =>
        {
            history.ToTable("JobOfferHistory");
            history.HasKey(item => item.Id);
            history.HasIndex(item => new { item.CompanyId, item.OfferId, item.OccurredAtUtc });
            history.Property(item => item.Action).HasMaxLength(80);
            history.Property(item => item.Currency).HasMaxLength(3).IsUnicode(false);
            history.Property(item => item.Note).HasMaxLength(500);
            history.Property(item => item.Compensation).HasPrecision(18, 2);
            history.HasOne<JobOffer>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.OfferId })
                .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<JobOfferOutcomeReceipt>(receipt =>
        {
            receipt.ToTable("JobOfferApprovalReceipts");
            receipt.HasKey(item => new { item.CompanyId, item.EventId });
            receipt.HasOne<JobOffer>().WithMany()
                .HasForeignKey(item => new { item.CompanyId, item.OfferId })
                .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
