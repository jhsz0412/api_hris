using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Offboarding.Application;
using Offboarding.Domain;

namespace Offboarding.Infrastructure.Persistence;

public sealed class OffboardingDbContext(DbContextOptions<OffboardingDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<OffboardingCase> Cases => Set<OffboardingCase>();
    public DbSet<ExitInterview> ExitInterviews => Set<ExitInterview>();
    public DbSet<OffboardingObligation> Obligations => Set<OffboardingObligation>();
    public DbSet<SeparationRequest> SeparationRequests => Set<SeparationRequest>();
    public DbSet<OffboardingTemplate> Templates => Set<OffboardingTemplate>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("offboarding");
        model.Entity<AuditEntry>().HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });
        model.Entity<OffboardingCase>(item =>
        {
            item.Property(x => x.RowVersion).IsRowVersion();
            item.Property(x => x.TemplateName).HasMaxLength(150);
            item.Property(x => x.Authorization).HasMaxLength(2000);
            item.Property(x => x.ReviewRemarks).HasMaxLength(2000);
            item.Property(x => x.ExecutionReference).HasMaxLength(50);
            item.Property(x => x.ExecutionLastError).HasMaxLength(2000);
            item.Property(x => x.ClosureRemarks).HasMaxLength(2000);
            item.Property(x => x.CancelReason).HasMaxLength(2000);
            item.Property(x => x.FinalPayReference).HasMaxLength(200);
            item.Property(x => x.FinalPayNotes).HasMaxLength(2000);
            item.Property(x => x.FinalPayStatus)
                .HasDefaultValue(FinalPayHandoffStatus.Pending)
                .HasSentinel((FinalPayHandoffStatus)0);
            item.HasAlternateKey(x => new { x.CompanyId, x.Id });
            item.HasIndex(x => new { x.CompanyId, x.EmployeeId }).IsUnique().HasFilter("[Status] <> 3");
            item.HasIndex(x => new { x.CompanyId, x.Source, x.SourceId }).IsUnique()
                .HasFilter("[SourceId] IS NOT NULL AND [Status] <> 3");
            item.HasIndex(x => new { x.CompanyId, x.Status, x.EffectiveDate });
            item.HasMany(x => x.Tasks).WithOne().HasForeignKey(x => new { x.CompanyId, x.CaseId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            item.HasMany(x => x.History).WithOne().HasForeignKey(x => new { x.CompanyId, x.CaseId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            item.HasMany(x => x.Obligations).WithOne().HasForeignKey(x => new { x.CompanyId, x.CaseId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            item.Ignore(x => x.ExitInterview);
            item.Ignore(x => x.HasExecutionStarted);
            item.Ignore(x => x.AllExecutionStepsCompleted);
            item.Ignore(x => x.IsFinalPayReady);
            item.ToTable("Cases", table => table.HasCheckConstraint("CK_OffboardingDates", "[LastWorkingDay] <= [EffectiveDate] AND [LastWorkingDay] <= [TargetDate]"));
        });
        model.Entity<OffboardingObligation>(obligation =>
        {
            obligation.ToTable("Obligations");
            obligation.Property(x => x.RowVersion).IsRowVersion();
            obligation.Property(x => x.ReferenceKey).HasMaxLength(200);
            obligation.Property(x => x.Description).HasMaxLength(2000);
            obligation.Property(x => x.ResolutionRemarks).HasMaxLength(2000);
            obligation.HasIndex(x => new { x.CompanyId, x.CaseId, x.Kind, x.ReferenceKey }).IsUnique();
            obligation.HasIndex(x => new { x.CompanyId, x.CaseId, x.Status });
        });
        model.Entity<ExitInterview>(interview =>
        {
            interview.ToTable("ExitInterviews");
            interview.Property(x => x.RowVersion).IsRowVersion();
            interview.Property(x => x.Interviewer).HasMaxLength(150);
            interview.Property(x => x.Reason).HasMaxLength(500);
            interview.Property(x => x.WhatWentWell).HasMaxLength(2000);
            interview.Property(x => x.WhatCouldImprove).HasMaxLength(2000);
            interview.Property(x => x.Suggestions).HasMaxLength(2000);
            interview.Property(x => x.Comments).HasMaxLength(2000);
            interview.Property(x => x.HrNotes).HasMaxLength(2000);
            interview.HasIndex(x => new { x.CompanyId, x.CaseId }).IsUnique();
            interview.HasOne<OffboardingCase>().WithMany().HasForeignKey(x => new { x.CompanyId, x.CaseId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ClearanceTask>(task =>
        {
            task.ToTable("ClearanceTasks");
            task.Property(x => x.Name).HasMaxLength(150);
            task.Property(x => x.Instructions).HasMaxLength(2000);
            task.Property(x => x.Remarks).HasMaxLength(2000);
            task.Ignore(x => x.RequiresSource);
            task.Ignore(x => x.HasValidWaiver);
            task.HasIndex(x => new { x.CompanyId, x.CaseId, x.Order }).IsUnique();
        });
        model.Entity<ClearanceHistory>(history =>
        {
            history.ToTable("ClearanceHistory");
            history.Property(x => x.Id).ValueGeneratedNever();
            history.Property(x => x.Action).HasMaxLength(40);
            history.Property(x => x.Remarks).HasMaxLength(2000);
            history.HasIndex(x => new { x.CompanyId, x.CaseId, x.AtUtc });
        });
        model.Entity<SeparationRequest>(request =>
        {
            request.Property(x => x.RowVersion).IsRowVersion();
            request.Property(x => x.Reason).HasMaxLength(2000);
            request.Property(x => x.ConfidentialRemarks).HasMaxLength(2000);
            request.Property(x => x.ClosureReason).HasMaxLength(2000);
            request.HasAlternateKey(x => new { x.CompanyId, x.Id });
            request.HasIndex(x => new { x.CompanyId, x.EmployeeId }).IsUnique()
                .HasFilter("[Current] = 1");
            request.HasIndex(x => x.NextAttemptUtc);
            request.HasMany(x => x.History).WithOne().HasForeignKey(x => new { x.CompanyId, x.RequestId })
                .HasPrincipalKey(x => new { x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            request.Ignore(x => x.Pending);
            request.Ignore(x => x.CanEdit);
            request.Ignore(x => x.DulyAuthorized);
            request.ToTable("SeparationRequests", table => table.HasCheckConstraint("CK_SeparationDates", "[EffectiveDate] >= [LastWorkingDay]"));
        });
        model.Entity<SeparationEvent>(history =>
        {
            history.Property(x => x.Id).ValueGeneratedNever();
            history.Property(x => x.Action).HasMaxLength(80);
            history.Property(x => x.Remarks).HasMaxLength(2000);
        });
        model.Entity<OffboardingTemplate>(template =>
        {
            template.Property(x => x.Name).HasMaxLength(150);
            template.Property(x => x.Description).HasMaxLength(2000);
            template.Property(x => x.RowVersion).IsRowVersion();
            template.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
            template.HasIndex(x => x.CompanyId).IsUnique().HasFilter("[IsDefault] = 1");
            template.ToTable("Templates", table =>
                table.HasCheckConstraint("CK_OffboardingTemplates_Checklist", "ISJSON([ChecklistJson]) = 1"));
        });
    }
}

internal sealed class TemplateRepository(OffboardingDbContext db) : ITemplateRepository
{
    public Task<OffboardingTemplate[]> ListAsync(Guid companyId, CancellationToken ct) =>
        db.Templates.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);
    public Task<OffboardingTemplate?> FindAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Templates.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    public void Add(OffboardingTemplate template) => db.Templates.Add(template);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class OffboardingSeeder(OffboardingDbContext db)
{
    public async Task SeedAsync(IEnumerable<Guid> companies, CancellationToken ct = default)
    {
        var configured = (await db.Templates.Select(x => x.CompanyId).Distinct().ToArrayAsync(ct)).ToHashSet();
        foreach (var company in companies.Distinct().Where(x => !configured.Contains(x)))
        {
            var template = new OffboardingTemplate(company);
            template.Revise("Standard offboarding", "Starter checklist for employee separation.", null, null, null, true, true,
            [
                new("Review employment and separation documentation", null, TaskResponsibility.Coordinator, null, 0, true, TaskVerification.Manual, null, null, ClearanceCategory.HrDocumentation),
                new("Review account and access handoff", null, TaskResponsibility.Coordinator, null, 0, false, TaskVerification.AccountReview, null, null, ClearanceCategory.ItEquipmentAndAccess),
                new("Record equipment and company property return", null, TaskResponsibility.Coordinator, null, 0, true, TaskVerification.Manual, null, null, ClearanceCategory.AdministrationProperty),
                new("Acknowledge departure instructions", null, TaskResponsibility.Employee, null, 0, false, TaskVerification.Acknowledgment, null, null, ClearanceCategory.EmployeeAcknowledgments)
            ]);
            db.Templates.Add(template);
        }
        await db.SaveChangesAsync(ct);
    }
}
