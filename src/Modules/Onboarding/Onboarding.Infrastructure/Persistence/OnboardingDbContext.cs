using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Onboarding.Application;
using Onboarding.Domain;

namespace Onboarding.Infrastructure.Persistence;

public sealed class OnboardingDbContext(DbContextOptions<OnboardingDbContext> options, IHttpContextAccessor? http = null)
    : AuditedDbContext(options, http)
{
    public DbSet<OnboardingTemplate> Templates => Set<OnboardingTemplate>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("onboarding");
        model.Entity<AuditEntry>().HasIndex(x => new { x.CompanyId, x.OccurredAtUtc });
        model.Entity<OnboardingTemplate>(template =>
        {
            template.Property(x => x.Name).HasMaxLength(150);
            template.Property(x => x.Description).HasMaxLength(2000);
            template.Property(x => x.RowVersion).IsRowVersion();
            template.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
            template.HasIndex(x => x.CompanyId).IsUnique().HasFilter("[IsDefault] = 1");
            template.ToTable("Templates", table =>
                table.HasCheckConstraint("CK_OnboardingTemplates_Checklist", "ISJSON([ChecklistJson]) = 1"));
        });
    }
}

internal sealed class TemplateRepository(OnboardingDbContext db) : ITemplateRepository
{
    public Task<OnboardingTemplate[]> ListAsync(Guid companyId, CancellationToken ct) =>
        db.Templates.AsNoTracking().Where(x => x.CompanyId == companyId).OrderBy(x => x.Name).ToArrayAsync(ct);
    public Task<OnboardingTemplate?> FindAsync(Guid companyId, Guid id, CancellationToken ct) =>
        db.Templates.SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
    public void Add(OnboardingTemplate template) => db.Templates.Add(template);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class OnboardingSeeder(OnboardingDbContext db)
{
    public async Task SeedAsync(IEnumerable<Guid> companies, CancellationToken ct = default)
    {
        var configured = (await db.Templates.Select(x => x.CompanyId).Distinct().ToArrayAsync(ct)).ToHashSet();
        foreach (var company in companies.Distinct().Where(x => !configured.Contains(x)))
        {
            var template = new OnboardingTemplate(company);
            template.Revise("Standard onboarding", "Starter checklist for new employees.", null, null, true, true,
            [
                new("Review employment contract", null, TaskResponsibility.Coordinator, null, 0, true, TaskVerification.Contract, null),
                new("Prepare employee account", null, TaskResponsibility.Coordinator, null, 0, false, TaskVerification.Account, null),
                new("Prepare workplace and equipment", null, TaskResponsibility.Coordinator, null, 0, true, TaskVerification.Manual, null),
                new("Confirm orientation attendance", null, TaskResponsibility.Employee, null, 7, true, TaskVerification.Manual, null)
            ]);
            db.Templates.Add(template);
        }
        await db.SaveChangesAsync(ct);
    }
}
