using Microsoft.EntityFrameworkCore;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

internal static class CareersModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<CareerVerification>(verification =>
        {
            verification.ToTable("CareerVerifications");
            verification.Property(x => x.Email).HasMaxLength(254);
            verification.Property(x => x.NormalizedEmail).HasMaxLength(254);
            verification.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false);
            verification.HasIndex(x => new { x.CompanyId, x.TokenHash }).IsUnique();
            verification.HasIndex(x => new { x.CompanyId, x.NormalizedEmail, x.IssuedAtUtc });
            verification.HasIndex(x => x.ExpiresAtUtc);
            verification.HasOne<JobPosting>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.PostingId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CareerAccessGrant>(access =>
        {
            access.ToTable("CareerAccessGrants");
            access.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false);
            access.Property(x => x.Reference).HasMaxLength(30).IsUnicode(false);
            access.Property(x => x.VerifiedEmail).HasMaxLength(254);
            access.HasIndex(x => new { x.CompanyId, x.Reference }).IsUnique();
            access.HasIndex(x => new { x.CompanyId, x.TokenHash }).IsUnique();
            access.HasIndex(x => new { x.CompanyId, x.SubmissionKey }).IsUnique();
            access.HasOne<JobPosting>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.PostingId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            access.HasOne<JobApplication>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.ApplicationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EmployeeApplicationDocument>(link =>
        {
            link.ToTable("EmployeeApplicationDocuments");
            link.HasKey(x => new { x.CompanyId, x.ApplicationId, x.DocumentId });
            link.HasOne<JobApplication>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.ApplicationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
