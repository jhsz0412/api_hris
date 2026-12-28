using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recruitment.Domain;

namespace Recruitment.Infrastructure.Persistence;

public sealed class RecruitmentDbContext(DbContextOptions<RecruitmentDbContext> options,
    IHttpContextAccessor? http = null) : AuditedDbContext(options, http)
{
    public DbSet<RecruitmentReference> References => Set<RecruitmentReference>();
    public DbSet<RecruitmentPipeline> Pipelines => Set<RecruitmentPipeline>();
    public DbSet<ManpowerRequest> ManpowerRequests => Set<ManpowerRequest>();
    public DbSet<ManpowerHistory> ManpowerHistories => Set<ManpowerHistory>();
    public DbSet<ManpowerAttachment> ManpowerAttachments => Set<ManpowerAttachment>();
    public DbSet<ManpowerOutcomeReceipt> ManpowerReceipts => Set<ManpowerOutcomeReceipt>();
    public DbSet<Vacancy> Vacancies => Set<Vacancy>();
    public DbSet<JobPosting> JobPostings => Set<JobPosting>();
    public DbSet<VacancyHistory> VacancyHistories => Set<VacancyHistory>();
    public DbSet<Candidate> Candidates => Set<Candidate>();
    public DbSet<CandidateNote> CandidateNotes => Set<CandidateNote>();
    public DbSet<CandidateEvent> CandidateEvents => Set<CandidateEvent>();
    public DbSet<CandidateFile> CandidateFiles => Set<CandidateFile>();
    public DbSet<CandidateFileDeletion> CandidateFileDeletions => Set<CandidateFileDeletion>();
    public DbSet<ApplicantCommunication> ApplicantCommunications => Set<ApplicantCommunication>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<ApplicationActivity> ApplicationActivities => Set<ApplicationActivity>();
    public DbSet<VacancyScreening> VacancyScreenings => Set<VacancyScreening>();
    public DbSet<Interview> Interviews => Set<Interview>();
    public DbSet<InterviewParticipant> InterviewParticipants => Set<InterviewParticipant>();
    public DbSet<InterviewHistory> InterviewHistories => Set<InterviewHistory>();
    public DbSet<InterviewScorecardTemplate> InterviewScorecardTemplates => Set<InterviewScorecardTemplate>();
    public DbSet<InterviewEvaluation> InterviewEvaluations => Set<InterviewEvaluation>();
    public DbSet<CandidateAssessment> CandidateAssessments => Set<CandidateAssessment>();
    public DbSet<CandidateAssessmentAttachment> CandidateAssessmentAttachments => Set<CandidateAssessmentAttachment>();
    public DbSet<CandidateVerification> CandidateVerifications => Set<CandidateVerification>();
    public DbSet<CandidateVerificationAttachment> CandidateVerificationAttachments => Set<CandidateVerificationAttachment>();
    public DbSet<CandidateSelection> CandidateSelections => Set<CandidateSelection>();
    public DbSet<CandidateSelectionHistory> CandidateSelectionHistories => Set<CandidateSelectionHistory>();
    public DbSet<CandidateSelectionOutcomeReceipt> CandidateSelectionReceipts => Set<CandidateSelectionOutcomeReceipt>();
    public DbSet<JobOffer> JobOffers => Set<JobOffer>();
    public DbSet<JobOfferHistory> JobOfferHistories => Set<JobOfferHistory>();
    public DbSet<JobOfferOutcomeReceipt> JobOfferReceipts => Set<JobOfferOutcomeReceipt>();
    public DbSet<CareerVerification> CareerVerifications => Set<CareerVerification>();
    public DbSet<CareerAccessGrant> CareerAccessGrants => Set<CareerAccessGrant>();
    public DbSet<EmployeeApplicationDocument> EmployeeApplicationDocuments => Set<EmployeeApplicationDocument>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("recruitment");
        builder.Entity<AuditEntry>(audit =>
        {
            audit.ToTable("AuditLogs");
            audit.HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });
        });
        builder.Entity<RecruitmentReference>(reference =>
        {
            ConfigureSetting(reference);
            reference.ToTable("References", table =>
            {
                table.HasCheckConstraint("CK_References_Kind", "[Kind] BETWEEN 1 AND 11");
                table.HasCheckConstraint("CK_References_SortOrder", "[SortOrder] BETWEEN 0 AND 9999");
            });
            reference.HasIndex(x => new { x.CompanyId, x.Kind, x.Code }).IsUnique();
        });
        builder.Entity<RecruitmentPipeline>(pipeline =>
        {
            ConfigureSetting(pipeline);
            pipeline.ToTable("Pipelines", table => table.HasCheckConstraint("CK_Pipelines_Revision", "[Revision] > 0"));
            pipeline.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
            pipeline.HasMany(x => x.Stages).WithOne().HasForeignKey(x => new { x.CompanyId, Id = x.PipelineId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<RecruitmentPipelineStage>(stage =>
        {
            stage.ToTable("PipelineStages", table => table.HasCheckConstraint("CK_PipelineStages_Position", "[Position] BETWEEN 1 AND 40"));
            stage.HasKey(x => new { x.CompanyId, x.PipelineId, x.StageId });
            stage.HasOne<RecruitmentReference>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.StageId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ManpowerRequest>(request =>
        {
            request.ToTable("ManpowerRequests", table =>
            {
                table.HasCheckConstraint("CK_ManpowerRequests_Headcount", "[RequestedHeadcount] BETWEEN 1 AND 1000 AND ([ApprovedHeadcount] IS NULL OR [ApprovedHeadcount] BETWEEN 1 AND [RequestedHeadcount])");
                table.HasCheckConstraint("CK_ManpowerRequests_Approval", "([Status] = 4 AND [ApprovedHeadcount] IS NOT NULL AND [ApprovalRequestId] IS NOT NULL) OR ([Status] <> 4 AND [ApprovedHeadcount] IS NULL)");
                table.HasCheckConstraint("CK_ManpowerRequests_Compensation", "([CompensationMin] IS NULL AND [CompensationMax] IS NULL AND [Currency] IS NULL) OR ([CompensationMin] IS NOT NULL AND [CompensationMax] IS NOT NULL AND [Currency] IS NOT NULL AND [CompensationMin] >= 0 AND [CompensationMax] >= [CompensationMin])");
            });
            request.HasKey(x => x.Id);
            request.HasAlternateKey(x => new { x.CompanyId, x.Id });
            request.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
            request.HasIndex(x => new { x.CompanyId, x.SubmissionKey }).IsUnique().HasFilter("[SubmissionKey] IS NOT NULL");
            request.HasIndex(x => new { x.CompanyId, x.CreatedAtUtc });
            request.HasIndex(x => new { x.CompanyId, x.RequesterEmployeeId, x.CreatedAtUtc });
            request.HasIndex(x => x.NextAttemptUtc).HasFilter("[NextAttemptUtc] IS NOT NULL");
            request.Property(x => x.Number).HasMaxLength(30).IsUnicode(false);
            request.Property(x => x.Currency).HasMaxLength(3).IsUnicode(false);
            request.Property(x => x.Justification).HasMaxLength(3000);
            request.Property(x => x.ClosureReason).HasMaxLength(500);
            request.Property(x => x.CompensationMin).HasPrecision(18, 2);
            request.Property(x => x.CompensationMax).HasPrecision(18, 2);
            request.Property(x => x.RowVersion).IsRowVersion();
        });
        builder.Entity<ManpowerHistory>(history =>
        {
            history.ToTable("ManpowerHistory");
            history.Property(x => x.Action).HasMaxLength(80);
            history.Property(x => x.Note).HasMaxLength(500);
            history.HasIndex(x => new { x.CompanyId, x.RequestId, x.OccurredAtUtc });
            history.HasOne<ManpowerRequest>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.RequestId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ManpowerAttachment>(attachment =>
        {
            attachment.ToTable("ManpowerAttachments");
            attachment.Property(x => x.StorageKey).HasMaxLength(300);
            attachment.Property(x => x.FileName).HasMaxLength(260);
            attachment.Property(x => x.ContentType).HasMaxLength(150);
            attachment.HasOne<ManpowerRequest>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.RequestId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ManpowerOutcomeReceipt>(receipt =>
        {
            receipt.ToTable("ManpowerApprovalReceipts");
            receipt.HasKey(x => new { x.CompanyId, x.EventId });
            receipt.HasOne<ManpowerRequest>().WithMany().HasForeignKey(x => new { x.CompanyId, Id = x.RequestId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        VacancyModel.Configure(builder);
        CandidateModel.Configure(builder);
        builder.Entity<ApplicantCommunication>(communication =>
        {
            communication.ToTable("ApplicantCommunications", table =>
            {
                table.HasCheckConstraint("CK_ApplicantCommunications_Type", "[Type] BETWEEN 1 AND 6");
                table.HasCheckConstraint("CK_ApplicantCommunications_References",
                    "(([Type] BETWEEN 1 AND 3 AND [InterviewId] IS NULL AND [InterviewStartsAtUtc] IS NULL) OR ([Type] BETWEEN 4 AND 6 AND [InterviewId] IS NOT NULL AND [InterviewStartsAtUtc] IS NOT NULL)) AND ([Type] <> 2 OR [StageCode] IS NOT NULL)");
                table.HasCheckConstraint("CK_ApplicantCommunications_State",
                    "[Attempts] >= 0 AND ([SentAtUtc] IS NULL OR ([SuppressedAtUtc] IS NULL AND [FailedAtUtc] IS NULL AND [LeaseUntilUtc] IS NULL)) AND ([SuppressedAtUtc] IS NULL OR ([FailedAtUtc] IS NULL AND [LeaseUntilUtc] IS NULL)) AND ([FailedAtUtc] IS NULL OR [LeaseUntilUtc] IS NULL)");
            });
            communication.HasAlternateKey(x => new { x.CompanyId, x.Id });
            communication.HasIndex(x => x.NextAttemptAtUtc)
                .HasFilter("[SentAtUtc] IS NULL AND [SuppressedAtUtc] IS NULL AND [FailedAtUtc] IS NULL");
            communication.HasIndex(x => new { x.CompanyId, x.InterviewId, x.CreatedAtUtc });
            communication.Property(x => x.RowVersion).IsRowVersion();
            communication.Property(x => x.StageCode).HasMaxLength(30).IsUnicode(false);
            communication.HasOne<Candidate>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.CandidateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            communication.HasOne<JobApplication>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.ApplicationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            communication.HasOne<Interview>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.InterviewId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<CandidateFileDeletion>(deletion =>
        {
            deletion.ToTable("CandidateFileDeletions");
            deletion.HasIndex(x => new { x.CompanyId, x.StorageKey }).IsUnique();
            deletion.HasIndex(x => x.NextAttemptAtUtc);
            deletion.Property(x => x.StorageKey).HasMaxLength(300).IsUnicode(false);
            deletion.Property(x => x.RowVersion).IsRowVersion();
        });
        CareersModel.Configure(builder);
        ApplicationPipelineModel.Configure(builder);
        InterviewModel.Configure(builder);
        AssessmentModel.Configure(builder);
        SelectionModel.Configure(builder);
        JobOfferModel.Configure(builder);
    }

    private static void ConfigureSetting<T>(EntityTypeBuilder<T> builder) where T : RecruitmentSetting
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(30).IsUnicode(false);
        builder.Property(x => x.Name).HasMaxLength(100);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        if (ChangeTracker.Entries().Any(x => (x.Entity is ManpowerHistory or ManpowerOutcomeReceipt or VacancyHistory or ApplicationActivity or InterviewHistory or
                CandidateAssessmentAttachment or CandidateVerificationAttachment or CandidateSelectionHistory or
                CandidateSelectionOutcomeReceipt or JobOfferHistory or JobOfferOutcomeReceipt or CandidateEvent or
                CandidateNote or CandidateFile or AuditEntry) &&
            x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Recruitment history and approval receipts are append only.");
        return base.SaveChangesAsync(ct);
    }
}
