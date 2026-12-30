using Benefits.Application;
using Benefits.Domain;
using Approvals.Application;
using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Benefits.Infrastructure;

public sealed class BenefitsDbContext(DbContextOptions<BenefitsDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<BenefitCategory> Categories => Set<BenefitCategory>();
    public DbSet<BenefitType> Types => Set<BenefitType>();
    public DbSet<BenefitProvider> Providers => Set<BenefitProvider>();
    public DbSet<BenefitPlan> Plans => Set<BenefitPlan>();
    public DbSet<BenefitPlanRevision> PlanRevisions => Set<BenefitPlanRevision>();
    public DbSet<BenefitEligibilityException> EligibilityExceptions => Set<BenefitEligibilityException>();
    public DbSet<BenefitStatutoryMembership> StatutoryMemberships => Set<BenefitStatutoryMembership>();
    public DbSet<BenefitEnrollment> Enrollments => Set<BenefitEnrollment>();
    public DbSet<BenefitEnrollmentDependent> EnrollmentDependents => Set<BenefitEnrollmentDependent>();
    public DbSet<BenefitEnrollmentHistory> EnrollmentHistory => Set<BenefitEnrollmentHistory>();
    public DbSet<BenefitEntitlement> Entitlements => Set<BenefitEntitlement>();
    public DbSet<BenefitEntitlementPeriod> EntitlementPeriods => Set<BenefitEntitlementPeriod>();
    public DbSet<BenefitRequest> Requests => Set<BenefitRequest>();
    public DbSet<BenefitRequestEvent> RequestEvents => Set<BenefitRequestEvent>();
    public DbSet<BenefitHandoff> Handoffs => Set<BenefitHandoff>();
    public DbSet<BenefitLedgerEntry> LedgerEntries => Set<BenefitLedgerEntry>();

    public static void Configure(DbContextOptionsBuilder options, string? connection = null) =>
        options.UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "benefits"));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("benefits");
        model.Entity<AuditEntry>().HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });

        model.Entity<BenefitCategory>(entity =>
        {
            entity.ToTable("Categories", table => table.HasCheckConstraint("CK_Benefits_Category_SortOrder", "[SortOrder] BETWEEN 0 AND 9999"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });

        model.Entity<BenefitType>(entity =>
        {
            entity.ToTable("Types", table => table.HasCheckConstraint("CK_Benefits_Type_AdministrationMethod", "[AdministrationMethod] BETWEEN 1 AND 7"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });

        model.Entity<BenefitProvider>(entity =>
        {
            entity.ToTable("Providers", table => table.HasCheckConstraint("CK_Benefits_Provider_Kind", "[Kind] BETWEEN 1 AND 5"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.ContactPerson).HasMaxLength(150);
            entity.Property(x => x.Email).HasMaxLength(254);
            entity.Property(x => x.Phone).HasMaxLength(30);
            entity.Property(x => x.Address).HasMaxLength(500);
            entity.Property(x => x.Notes).HasMaxLength(2000);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });

        model.Entity<BenefitPlan>(entity =>
        {
            entity.ToTable("Plans", table => table.HasCheckConstraint("CK_Benefits_Plan_Status", "[Status] BETWEEN 1 AND 3"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        });

        model.Entity<BenefitPlanRevision>(entity =>
        {
            entity.ToTable("PlanRevisions");
            entity.Property(x => x.CategoryName).HasMaxLength(100);
            entity.Property(x => x.BenefitTypeName).HasMaxLength(100);
            entity.Property(x => x.ProviderName).HasMaxLength(150);
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.PlanId, x.Number }).IsUnique();
            entity.HasOne<BenefitPlan>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PlanId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<BenefitEligibilityException>(entity =>
        {
            entity.ToTable("EligibilityExceptions",
                table => table.HasCheckConstraint("CK_Benefits_EligibilityException_Type", "[ExceptionType] BETWEEN 1 AND 2"));
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.PlanId, x.EmployeeId });
            entity.HasOne<BenefitPlan>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PlanId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<BenefitStatutoryMembership>(entity =>
        {
            entity.ToTable("StatutoryMemberships", table => table
                .HasCheckConstraint("CK_Benefits_Membership_Domain",
                    "[Program] BETWEEN 1 AND 4 AND [VerificationStatus] BETWEEN 1 AND 4"));
            entity.Property(x => x.RegistrationReference).HasMaxLength(100);
            entity.Property(x => x.EmployerCoverageContext).HasMaxLength(500);
            entity.Property(x => x.DocumentReference).HasMaxLength(300);
            entity.Property(x => x.Notes).HasMaxLength(1000);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Program }).IsUnique();
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId });
        });

        model.Entity<BenefitEnrollment>(entity =>
        {
            entity.ToTable("Enrollments", table => table.HasCheckConstraint("CK_Benefits_Enrollment_Domain",
                "[Status] BETWEEN 1 AND 6 AND [PremiumArrangement] BETWEEN 1 AND 3 AND [PlanRevisionNumber] > 0"));
            entity.Property(x => x.PlanCode).HasMaxLength(40);
            entity.Property(x => x.CategoryName).HasMaxLength(100);
            entity.Property(x => x.BenefitTypeName).HasMaxLength(100);
            entity.Property(x => x.ProviderName).HasMaxLength(150);
            entity.Property(x => x.ProviderReference).HasMaxLength(150);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.PlanId });
            entity.HasIndex(x => new { x.CompanyId, x.PlanId });
            entity.HasOne<BenefitPlan>().WithMany().HasForeignKey(x => new { x.CompanyId, x.PlanId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<BenefitPlanRevision>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.PlanRevisionId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<BenefitEnrollmentDependent>(entity =>
        {
            entity.Property(x => x.CoverageLimit).HasPrecision(18, 2);
            entity.ToTable("EnrollmentDependents", table => table
                .HasCheckConstraint("CK_Benefits_EnrollmentDependent_Verification", "[VerificationStatus] BETWEEN 1 AND 4"));
            entity.Property(x => x.FullName).HasMaxLength(200);
            entity.Property(x => x.Relationship).HasMaxLength(100);
            entity.Property(x => x.SexCode).HasMaxLength(20);
            entity.Property(x => x.DocumentReference).HasMaxLength(300);
            entity.Property(x => x.Notes).HasMaxLength(1000);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EnrollmentId, x.OrganizationDependentId }).IsUnique();
            entity.HasOne<BenefitEnrollment>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.EnrollmentId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<BenefitEnrollmentHistory>(entity =>
        {
            entity.ToTable("EnrollmentHistory");
            entity.Property(x => x.Action).HasMaxLength(50);
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.Details).HasMaxLength(2000);
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EnrollmentId, x.OccurredAtUtc });
            entity.HasOne<BenefitEnrollment>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.EnrollmentId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<BenefitHandoff>(entity =>
        {
            entity.ToTable("Handoffs");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.CompanyId, x.Kind, x.SourceId, x.Version }).IsUnique();
            entity.Property(x => x.TermsJson).IsRequired();
        });
        model.Entity<BenefitRequest>(entity =>
        {
            entity.ToTable("Requests");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Status });
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.ReceiptReference });
            entity.HasIndex(x => new { x.CompanyId, x.SubmissionKey }).IsUnique().HasFilter("[SubmissionKey] IS NOT NULL");
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.Property(x => x.PlanName).HasMaxLength(150);
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.Remarks).HasMaxLength(1000);
            entity.Property(x => x.DecisionReason).HasMaxLength(1000);
            entity.Property(x => x.ReceiptReference).HasMaxLength(100);
            entity.Property(x => x.SettlementReference).HasMaxLength(150);
            entity.Property(x => x.RequestedAmount).HasPrecision(18, 2);
            entity.Property(x => x.ApprovedAmount).HasPrecision(18, 2);
        });
        model.Entity<BenefitRequestEvent>(entity =>
        {
            entity.ToTable("RequestEvents");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.CompanyId, x.RequestId, x.OccurredAtUtc });
            entity.Property(x => x.Action).HasMaxLength(100);
            entity.HasOne<BenefitRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<BenefitEntitlement>(entity =>
        {
            entity.ToTable("Entitlements", table => table.HasCheckConstraint("CK_Benefits_Entitlement_Domain",
                "[Unit] BETWEEN 1 AND 2 AND [PeriodType] BETWEEN 1 AND 5 AND [PeriodAmount] > 0 AND " +
                "[MaxCarryoverAmount] >= 0 AND [EffectiveTo] >= [EffectiveFrom]"));
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.Notes).HasMaxLength(1000);
            entity.Property(x => x.PeriodAmount).HasPrecision(18, 2);
            entity.Property(x => x.MaxCarryoverAmount).HasPrecision(18, 2);
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
            entity.HasIndex(x => new { x.CompanyId, x.EnrollmentId });
            entity.HasIndex(x => new { x.CompanyId, x.EmployeeId });
            entity.HasIndex(x => new { x.CompanyId, x.PlanId });
            entity.HasOne<BenefitEnrollment>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.EnrollmentId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<BenefitEntitlementPeriod>(entity =>
        {
            entity.ToTable("EntitlementPeriods", table => table.HasCheckConstraint("CK_Benefits_EntitlementPeriod_Domain",
                "[Status] BETWEEN 1 AND 2 AND [PeriodAmount] >= 0 AND [GrantAmount] >= 0 AND " +
                "[PeriodEndDate] >= [PeriodStartDate]"));
            entity.Property(x => x.PeriodAmount).HasPrecision(18, 2);
            entity.Property(x => x.GrantAmount).HasPrecision(18, 2);
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.EntitlementId, x.PeriodStartDate }).IsUnique();
            entity.HasOne<BenefitEntitlement>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.EntitlementId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<BenefitLedgerEntry>(entity =>
        {
            entity.ToTable("LedgerEntries", table => table.HasCheckConstraint("CK_Benefits_LedgerEntry_Domain",
                "[EntryType] BETWEEN 1 AND 8 AND [Amount] <> 0"));
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100);
            entity.Property(x => x.SourceReference).HasMaxLength(200);
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.HasAlternateKey(x => new { x.CompanyId, x.Id });
            entity.HasIndex(x => new { x.CompanyId, x.IdempotencyKey }).IsUnique();
            entity.HasIndex(x => new { x.CompanyId, x.EntitlementId, x.OccurredAtUtc });
            entity.HasIndex(x => new { x.CompanyId, x.PeriodId });
            entity.HasIndex(x => new { x.CompanyId, x.RelatedEntryId });
            entity.HasOne<BenefitEntitlement>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.EntitlementId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<BenefitEntitlementPeriod>().WithMany()
                .HasForeignKey(x => new { x.CompanyId, x.PeriodId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public static class BenefitsRegistration
{
    public static IServiceCollection AddBenefits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<BenefitsDbContext>(options =>
            BenefitsDbContext.Configure(options, configuration.GetConnectionString("HrisSys")));
        services.AddScoped<BenefitCatalogRepository>();
        services.AddScoped<IBenefitCatalog>(sp => sp.GetRequiredService<BenefitCatalogRepository>());
        services.AddScoped<IBenefitEligibilityStore>(sp => sp.GetRequiredService<BenefitCatalogRepository>());
        services.AddScoped<IBenefitEnrollmentStore>(sp => sp.GetRequiredService<BenefitCatalogRepository>());
        services.AddScoped<IBenefitEntitlementStore>(sp => sp.GetRequiredService<BenefitCatalogRepository>());
        services.AddScoped<BenefitCatalogService>();
        services.AddScoped<BenefitPlanService>();
        services.AddScoped<BenefitEligibilityService>();
        services.AddScoped<BenefitStatutoryMembershipService>();
        services.AddScoped<BenefitEnrollmentService>();
        services.AddScoped<BenefitEntitlementService>();
        services.AddScoped<IBenefitRequestStore, BenefitRequestRepository>();
        services.AddScoped<BenefitRequestService>();
        services.AddScoped<BenefitRequestResolution>();
        services.AddScoped<MyBenefitsService>();
        services.AddScoped<BenefitCoverageReviewService>();
        services.AddScoped<BenefitOverviewService>();
        services.AddScoped<BenefitHandoffService>();
        services.AddScoped<IBenefitOverviewStore, BenefitReportingRepository>();
        services.AddScoped<IBenefitHandoffStore, BenefitReportingRepository>();
        services.AddScoped<BenefitApprovalAttempt>();
        services.AddScoped<BenefitApprovalProcessor>();
        services.AddScoped<IApprovalSubmissionSource, BenefitApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, BenefitApprovalOutcome>();
        services.AddSingleton<IApprovalConsumerRegistration, BenefitApprovalRegistration>();
        services.AddHostedService<BenefitApprovalRecovery>();
        return services;
    }
}

internal sealed class BenefitCatalogRepository(BenefitsDbContext db) : IBenefitCatalog, IBenefitEligibilityStore,
    IBenefitEnrollmentStore, IBenefitEntitlementStore
{
    public Task<BenefitCategory[]> CategoriesAsync(Guid companyId, CancellationToken ct) =>
        db.Categories.AsNoTracking().Where(x => x.CompanyId == companyId)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToArrayAsync(ct);

    public Task<BenefitCategory?> CategoryAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Categories.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitType[]> TypesAsync(Guid companyId, CancellationToken ct) =>
        db.Types.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<BenefitType?> TypeAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Types.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitProvider[]> ProvidersAsync(Guid companyId, CancellationToken ct) =>
        db.Providers.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);

    public Task<BenefitProvider?> ProviderAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Providers.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitPlan[]> PlansAsync(Guid companyId, CancellationToken ct) =>
        db.Plans.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Code).ToArrayAsync(ct);

    public Task<BenefitPlan?> PlanAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Plans.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitPlanRevision[]> RevisionsAsync(Guid companyId, Guid planId, CancellationToken ct) =>
        db.PlanRevisions.AsNoTracking().Where(x => x.CompanyId == companyId && x.PlanId == planId)
            .OrderByDescending(x => x.Number).ToArrayAsync(ct);

    public void Add(BenefitCategory value) => db.Categories.Add(value);
    public void Add(BenefitType value) => db.Types.Add(value);
    public void Add(BenefitProvider value) => db.Providers.Add(value);
    public void Add(BenefitPlan value) => db.Plans.Add(value);
    public void Add(BenefitPlanRevision value) => db.PlanRevisions.Add(value);

    public Task<BenefitEligibilityException[]> EligibilityExceptionsAsync(Guid companyId, Guid planId,
        CancellationToken ct) =>
        db.EligibilityExceptions.AsNoTracking().Where(x => x.CompanyId == companyId && x.PlanId == planId)
            .OrderByDescending(x => x.UpdatedAtUtc ?? x.CreatedAtUtc).ToArrayAsync(ct);

    public Task<BenefitEligibilityException?> EligibilityExceptionAsync(Guid companyId, Guid planId, Guid id,
        CancellationToken ct) =>
        db.EligibilityExceptions.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.PlanId == planId && x.Id == id, ct);

    public void Add(BenefitEligibilityException value) => db.EligibilityExceptions.Add(value);

    public Task<BenefitStatutoryMembership[]> MembershipsAsync(Guid companyId, Guid? employeeId, CancellationToken ct) =>
        db.StatutoryMemberships.AsNoTracking().Where(x => x.CompanyId == companyId &&
            (!employeeId.HasValue || x.EmployeeId == employeeId.Value)).ToArrayAsync(ct);

    public Task<BenefitStatutoryMembership?> MembershipAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.StatutoryMemberships.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<bool> MembershipExistsAsync(Guid companyId, Guid employeeId, BenefitStatutoryProgram program,
        Guid? exceptId, CancellationToken ct) =>
        db.StatutoryMemberships.AnyAsync(x => x.CompanyId == companyId && x.EmployeeId == employeeId &&
            x.Program == program && (!exceptId.HasValue || x.Id != exceptId.Value), ct);

    public void Add(BenefitStatutoryMembership value) => db.StatutoryMemberships.Add(value);

    public Task RecordMembershipRevealAsync(Guid companyId, Guid membershipId, Guid actorUserId, CancellationToken ct)
    {
        db.AuditLogs.Add(new AuditEntry
        {
            CompanyId = companyId, ActorUserId = actorUserId, Entity = nameof(BenefitStatutoryMembership),
            RecordKey = membershipId.ToString(), Action = "GovernmentIdentificationRevealed"
        });
        return db.SaveChangesAsync(ct);
    }

    public Task<BenefitEnrollment[]> EnrollmentsAsync(Guid companyId, Guid? employeeId, Guid? planId,
        CancellationToken ct) =>
        db.Enrollments.AsNoTracking().Where(x => x.CompanyId == companyId &&
            (!employeeId.HasValue || x.EmployeeId == employeeId.Value) &&
            (!planId.HasValue || x.PlanId == planId.Value)).ToArrayAsync(ct);

    public Task<BenefitEnrollment?> EnrollmentAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Enrollments.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<BenefitEnrollmentDependent[]> DependentsAsync(Guid companyId, Guid[] enrollmentIds,
        CancellationToken ct) =>
        db.EnrollmentDependents.AsNoTracking().Where(x => x.CompanyId == companyId &&
            enrollmentIds.Contains(x.EnrollmentId)).ToArrayAsync(ct);

    public Task<BenefitEnrollmentDependent?> DependentAsync(Guid companyId, Guid enrollmentId, Guid id,
        CancellationToken ct) =>
        db.EnrollmentDependents.SingleOrDefaultAsync(x => x.CompanyId == companyId &&
            x.EnrollmentId == enrollmentId && x.Id == id, ct);

    public Task<BenefitEnrollmentHistory[]> HistoryAsync(Guid companyId, Guid enrollmentId, CancellationToken ct) =>
        db.EnrollmentHistory.AsNoTracking().Where(x => x.CompanyId == companyId && x.EnrollmentId == enrollmentId)
            .OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Action).ToArrayAsync(ct);

    public void Add(BenefitEnrollment value) => db.Enrollments.Add(value);
    public void Add(BenefitEnrollmentDependent value) => db.EnrollmentDependents.Add(value);
    public void Add(BenefitEnrollmentHistory value) => db.EnrollmentHistory.Add(value);

    public Task<BenefitEntitlement[]> EntitlementsAsync(Guid companyId, Guid? enrollmentId, Guid? employeeId,
        Guid? planId, CancellationToken ct) =>
        db.Entitlements.AsNoTracking().Where(x => x.CompanyId == companyId &&
            (!enrollmentId.HasValue || x.EnrollmentId == enrollmentId.Value) &&
            (!employeeId.HasValue || x.EmployeeId == employeeId.Value) &&
            (!planId.HasValue || x.PlanId == planId.Value)).OrderByDescending(x => x.CreatedAtUtc).ToArrayAsync(ct);

    public Task<BenefitEntitlement?> EntitlementAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Entitlements.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);

    public Task<bool> EntitlementCodeExistsAsync(Guid companyId, string code, Guid? exceptId, CancellationToken ct) =>
        db.Entitlements.AnyAsync(x => x.CompanyId == companyId && x.Code == code &&
            (!exceptId.HasValue || x.Id != exceptId.Value), ct);

    public Task<BenefitEntitlementPeriod[]> PeriodsAsync(Guid companyId, Guid entitlementId, CancellationToken ct) =>
        db.EntitlementPeriods.Where(x => x.CompanyId == companyId &&
            x.EntitlementId == entitlementId).OrderBy(x => x.PeriodStartDate).ToArrayAsync(ct);

    public Task<BenefitLedgerEntry[]> LedgerAsync(Guid companyId, Guid entitlementId, Guid? periodId,
        CancellationToken ct) =>
        db.LedgerEntries.AsNoTracking().Where(x => x.CompanyId == companyId && x.EntitlementId == entitlementId &&
            (!periodId.HasValue || x.PeriodId == periodId.Value))
            .OrderBy(x => x.EffectiveDate).ThenBy(x => x.OccurredAtUtc).ToArrayAsync(ct);

    public Task<BenefitLedgerEntry?> LedgerEntryAsync(Guid companyId, Guid entitlementId, Guid entryId,
        CancellationToken ct) =>
        db.LedgerEntries.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.EntitlementId == entitlementId &&
            x.Id == entryId, ct);

    public Task<BenefitLedgerEntry?> LedgerByIdempotencyKeyAsync(Guid companyId, string key, CancellationToken ct) =>
        db.LedgerEntries.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == companyId &&
            x.IdempotencyKey == key, ct);

    public void Add(BenefitEntitlement value) => db.Entitlements.Add(value);
    public void Add(BenefitEntitlementPeriod value) => db.EntitlementPeriods.Add(value);
    public void Add(BenefitLedgerEntry value) => db.LedgerEntries.Add(value);

    public async Task<T> InTransactionAsync<T>(Guid companyId, Func<Task<T>> action, CancellationToken ct)
    {
        if (!db.Database.IsRelational() || db.Database.CurrentTransaction is not null) return await action();
        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, ct);
        try
        {
            var resource = $"benefits-ledger:{companyId:N}";
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @result < 0 THROW 51004, 'Benefits ledger lock unavailable.', 1;
                """, ct);
            var result = await action();
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 or 51004 })
        {
            throw new InvalidOperationException("A concurrent ledger operation interrupted this change. Try again.", error);
        }
        finally { db.ChangeTracker.Clear(); }
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
