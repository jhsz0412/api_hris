using Approvals.Application;
using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Performance.Application;
using Performance.Domain;

namespace Performance.Infrastructure;

public sealed class PerformanceDbContext(DbContextOptions<PerformanceDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<EvaluationTemplate> Templates => Set<EvaluationTemplate>();
    public DbSet<EvaluationTemplateRevision> Revisions => Set<EvaluationTemplateRevision>();
    public DbSet<EvaluationRatingScale> Scales => Set<EvaluationRatingScale>();
    public DbSet<EvaluationType> Types => Set<EvaluationType>();
    public DbSet<EvaluationPeriod> Periods => Set<EvaluationPeriod>();
    public DbSet<EmployeeEvaluation> Evaluations => Set<EmployeeEvaluation>();
    public DbSet<PerformanceLifecycleEvent> LifecycleEvents => Set<PerformanceLifecycleEvent>();
    public DbSet<EvaluationGoal> Goals => Set<EvaluationGoal>();
    public DbSet<SelfAssessment> SelfAssessments => Set<SelfAssessment>();
    public DbSet<SelfAssessmentSubmission> SelfAssessmentSubmissions => Set<SelfAssessmentSubmission>();
    public DbSet<SupervisorReview> SupervisorReviews => Set<SupervisorReview>();
    public DbSet<SupervisorReviewSubmission> SupervisorReviewSubmissions => Set<SupervisorReviewSubmission>();
    public DbSet<FinalEvaluationResult> FinalResults => Set<FinalEvaluationResult>();
    public DbSet<ImprovementPlan> ImprovementPlans => Set<ImprovementPlan>();
    public DbSet<ImprovementPlanEvent> ImprovementPlanEvents => Set<ImprovementPlanEvent>();

    public static void Configure(DbContextOptionsBuilder options, string? connection = null) =>
        options.UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "performance"));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("performance");
        model.Entity<AuditEntry>().HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });
        model.Entity<EvaluationTemplate>(entity =>
        {
            entity.ToTable("Templates", table => table.HasCheckConstraint("CK_Performance_Template_Status", "[Status] BETWEEN 1 AND 3"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });
        model.Entity<EvaluationTemplateRevision>(entity =>
        {
            entity.Property(x => x.EvaluationTypeName).HasMaxLength(100);
            entity.Property(x => x.RatingScaleName).HasMaxLength(100);
            entity.HasIndex(x => new { x.CompanyId, x.TemplateId, x.Number }).IsUnique();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasOne<EvaluationTemplate>().WithMany().HasForeignKey(x => new { x.CompanyId, x.TemplateId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EvaluationRatingScale>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });
        model.Entity<EvaluationType>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });
        model.Entity<EvaluationPeriod>(entity =>
        {
            entity.ToTable("Periods", table => table.HasCheckConstraint("CK_Performance_Period_Status", "[Status] BETWEEN 1 AND 5"));
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Status, x.CoverageStart });
            entity.ComplexProperty(x => x.Deadlines);
            entity.HasOne<EvaluationTemplateRevision>().WithMany().HasForeignKey(x => new { x.CompanyId, x.TemplateRevisionId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EmployeeEvaluation>(entity =>
        {
            entity.Property(x => x.ReviewerName).HasMaxLength(250);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.PeriodId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.PeriodId, x.EmployeeId, x.DistinctKey }).IsUnique();
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId });
            entity.HasIndex(x => new { x.CompanyId, x.ReviewerEmployeeId, x.Status });
            entity.ComplexProperty(x => x.Employment, item =>
            {
                item.Property(x => x.EmployeeNumber).HasMaxLength(50);
                item.Property(x => x.EmployeeName).HasMaxLength(250);
                item.Property(x => x.DepartmentName).HasMaxLength(200);
                item.Property(x => x.PositionName).HasMaxLength(200);
                item.Property(x => x.EmploymentTypeName).HasMaxLength(200);
            });
            entity.HasOne<EvaluationPeriod>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PeriodId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EvaluationTemplateRevision>().WithMany().HasForeignKey(x => new { x.CompanyId, x.TemplateRevisionId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PerformanceLifecycleEvent>(entity =>
        {
            entity.Property(x => x.Action).HasMaxLength(100);
            entity.Property(x => x.Reason).HasMaxLength(2000);
            entity.HasIndex(x => new { x.CompanyId, x.PeriodId, x.EvaluationId, x.OccurredAtUtc });
            entity.HasOne<EvaluationPeriod>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PeriodId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EmployeeEvaluation>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PeriodId, x.EvaluationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.PeriodId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EvaluationGoal>(entity =>
        {
            entity.ToTable("Goals", table => table.HasCheckConstraint("CK_Performance_Goal_Status", "[Status] BETWEEN 1 AND 6"));
            entity.Property(x => x.Weight).HasPrecision(10, 6);
            entity.Property(x => x.Actual).HasPrecision(16, 4);
            entity.Property(x => x.Remarks).HasMaxLength(2000);
            entity.Property(x => x.VerificationRemarks).HasMaxLength(2000);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.ComplexProperty(x => x.Target, target =>
            {
                target.Property(x => x.Title).HasMaxLength(150);
                target.Property(x => x.Description).HasMaxLength(2000);
                target.Property(x => x.Unit).HasMaxLength(60);
                target.Property(x => x.Baseline).HasPrecision(16, 4);
                target.Property(x => x.Target).HasPrecision(16, 4);
                target.Property(x => x.ExpectedOutcome).HasMaxLength(2000);
            });
            entity.HasIndex(x => new { x.CompanyId, x.EvaluationId, x.Category, x.Criterion }).IsUnique().HasFilter("[Status] <> 6");
            entity.HasOne<EmployeeEvaluation>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PeriodId, x.EvaluationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.PeriodId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SelfAssessment>(entity =>
        {
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.Property(x => x.ReturnReason).HasMaxLength(2000);
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EvaluationId }).IsUnique();
            entity.HasOne<EmployeeEvaluation>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PeriodId, x.EvaluationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.PeriodId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SelfAssessmentSubmission>(entity =>
        {
            entity.HasIndex(x => new { x.CompanyId, x.AssessmentId, x.Number }).IsUnique();
            entity.HasOne<SelfAssessment>().WithMany().HasForeignKey(x => new { x.CompanyId, x.AssessmentId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SupervisorReview>(entity =>
        {
            entity.Ignore(x => x.IsSubmitted);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.Property(x => x.ReturnReason).HasMaxLength(2000);
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EvaluationId, x.ReviewerRevision }).IsUnique();
            entity.HasOne<EmployeeEvaluation>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PeriodId, x.EvaluationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.PeriodId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SupervisorReviewSubmission>(entity =>
        {
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.ReviewId, x.Number }).IsUnique();
            entity.HasOne<SupervisorReview>().WithMany().HasForeignKey(x => new { x.CompanyId, x.ReviewId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<FinalEvaluationResult>(entity =>
        {
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.Ignore(x => x.Pending);
            entity.Property(x => x.Rating).HasPrecision(5, 2);
            entity.Property(x => x.SupervisorRating).HasPrecision(5, 2);
            entity.Property(x => x.Classification).HasMaxLength(100);
            entity.Property(x => x.Comments).HasMaxLength(4000);
            entity.Property(x => x.AdjustmentReason).HasMaxLength(2000);
            entity.Property(x => x.AmendmentReason).HasMaxLength(2000);
            entity.Property(x => x.ReturnReason).HasMaxLength(2000);
            entity.Property(x => x.ApprovalMessage).HasMaxLength(2000);
            entity.Property(x => x.AcknowledgmentComment).HasMaxLength(2000);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasIndex(x => new { x.CompanyId, x.EvaluationId, x.Version }).IsUnique();
            entity.HasIndex(x => new { x.CompanyId, x.SubmissionKey }).IsUnique().HasFilter("[SubmissionKey] IS NOT NULL");
            entity.HasIndex(x => x.NextAttemptUtc).HasFilter("[NextAttemptUtc] IS NOT NULL");
            entity.HasOne<EmployeeEvaluation>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PeriodId, x.EvaluationId })
                .HasPrincipalKey(x => new { x.CompanyId, x.PeriodId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SupervisorReviewSubmission>().WithMany().HasForeignKey(x => new { x.CompanyId, x.SupervisorSubmissionId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ImprovementPlan>(entity =>
        {
            entity.Ignore(x => x.IsActive);
            entity.Property(x => x.EmployeeName).HasMaxLength(250);
            entity.Property(x => x.EmployeeNumber).HasMaxLength(50);
            entity.Property(x => x.SupervisorName).HasMaxLength(250);
            entity.Property(x => x.Title).HasMaxLength(150);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.CreationKey }).IsUnique();
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.TargetDate });
            entity.HasIndex(x => new { x.CompanyId, x.SupervisorEmployeeId, x.Status });
            entity.HasOne<FinalEvaluationResult>().WithMany().HasForeignKey(x => new { x.CompanyId, x.FinalResultId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ImprovementPlanEvent>(entity =>
        {
            entity.Property(x => x.Action).HasMaxLength(100);
            entity.Property(x => x.Remarks).HasMaxLength(2000);
            entity.HasIndex(x => new { x.CompanyId, x.PlanId, x.OccurredAtUtc });
            entity.HasOne<ImprovementPlan>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PlanId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public static class PerformanceRegistration
{
    public static IServiceCollection AddPerformance(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<PerformanceDbContext>(options => PerformanceDbContext.Configure(options, configuration.GetConnectionString("HrisSys")));
        services.AddScoped<IPerformanceTemplates, PerformanceTemplateRepository>();
        services.AddScoped<EvaluationTemplateService>();
        services.AddScoped<IPerformanceEvaluations, PerformanceEvaluationRepository>();
        services.AddScoped<PerformancePeriodService>();
        services.AddScoped<IPerformanceGoals, PerformanceGoalRepository>();
        services.AddScoped<PerformanceGoalService>();
        services.AddScoped<ISelfAssessments, SelfAssessmentRepository>();
        services.AddScoped<SelfAssessmentService>();
        services.AddScoped<ISupervisorReviews, SupervisorReviewRepository>();
        services.AddScoped<SupervisorReviewService>();
        services.AddScoped<IFinalEvaluations, FinalEvaluationRepository>();
        services.AddScoped<FinalEvaluationService>();
        services.AddScoped<PerformanceApprovalAttempt>();
        services.AddScoped<PerformanceApprovalProcessor>();
        services.AddScoped<IApprovalSubmissionSource, PerformanceApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, PerformanceApprovalOutcome>();
        services.AddSingleton<IApprovalConsumerRegistration, PerformanceApprovalRegistration>();
        services.AddHostedService<PerformanceApprovalRecovery>();
        services.AddScoped<IImprovementPlans, ImprovementPlanRepository>();
        services.AddScoped<ImprovementPlanService>();
        services.AddScoped<IPerformanceHistory, PerformanceHistoryRepository>();
        services.AddScoped<PerformanceHistoryService>();
        services.AddScoped<PerformanceSourceService>();
        return services;
    }
}

internal sealed class PerformanceGoalRepository(PerformanceDbContext db) : IPerformanceGoals
{
    public Task<EvaluationGoal[]> ListAsync(Guid company, Guid evaluation, CancellationToken ct) =>
        db.Goals.AsNoTracking().Where(x => x.CompanyId == company && x.EvaluationId == evaluation)
            .OrderBy(x => x.Category).ThenBy(x => x.Criterion).ThenBy(x => x.Status).ToArrayAsync(ct);
    public Task<EvaluationGoal?> FindAsync(Guid company, Guid evaluation, Guid goal, CancellationToken ct) =>
        db.Goals.SingleOrDefaultAsync(x => x.CompanyId == company && x.EvaluationId == evaluation && x.Id == goal, ct);
    public void Add(EvaluationGoal goal) => db.Goals.Add(goal);
}

internal sealed class PerformanceTemplateRepository(PerformanceDbContext db) : IPerformanceTemplates
{
    public Task<EvaluationTemplate[]> TemplatesAsync(Guid companyId, CancellationToken ct) =>
        db.Templates.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Code).ToArrayAsync(ct);

    public Task<EvaluationRatingScale[]> ScalesAsync(Guid companyId, CancellationToken ct) =>
        db.Scales.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<EvaluationType[]> TypesAsync(Guid companyId, CancellationToken ct) =>
        db.Types.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<EvaluationTemplate?> TemplateAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Templates.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<EvaluationRatingScale?> ScaleAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Scales.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<EvaluationType?> TypeAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Types.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<EvaluationTemplateRevision[]> RevisionsAsync(Guid companyId, Guid templateId, CancellationToken ct) =>
        db.Revisions.AsNoTracking().Where(x => x.CompanyId == companyId && x.TemplateId == templateId)
            .OrderByDescending(x => x.Number).ToArrayAsync(ct);

    public void Add(EvaluationTemplate value) => db.Templates.Add(value);
    public void Add(EvaluationRatingScale value) => db.Scales.Add(value);
    public void Add(EvaluationType value) => db.Types.Add(value);
    public void Add(EvaluationTemplateRevision value) => db.Revisions.Add(value);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
