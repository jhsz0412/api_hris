using BuildingBlocks.Infrastructure;
using EmployeeRelations.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class EmployeeRelationsCompanyReference
{
    public Guid Id { get; set; }
}

public sealed class EmployeeRelationsDbContext(
    DbContextOptions<EmployeeRelationsDbContext> options,
    IHttpContextAccessor? http = null) : AuditedDbContext(options, http)
{
    public DbSet<IncidentType> IncidentTypes => Set<IncidentType>();
    public DbSet<ViolationClassification> ViolationClassifications => Set<ViolationClassification>();
    public DbSet<SeverityLevel> SeverityLevels => Set<SeverityLevel>();
    public DbSet<DisciplinaryActionType> DisciplinaryActionTypes => Set<DisciplinaryActionType>();
    public DbSet<CaseClosureReason> CaseClosureReasons => Set<CaseClosureReason>();
    public DbSet<ConductPolicy> ConductPolicies => Set<ConductPolicy>();
    public DbSet<ConductPolicyVersion> ConductPolicyVersions => Set<ConductPolicyVersion>();
    public DbSet<ViolationCategory> ViolationCategories => Set<ViolationCategory>();
    public DbSet<PolicyOffense> PolicyOffenses => Set<PolicyOffense>();
    public DbSet<IncidentReport> IncidentReports => Set<IncidentReport>();
    public DbSet<IncidentParticipant> IncidentParticipants => Set<IncidentParticipant>();
    public DbSet<IncidentWitness> IncidentWitnesses => Set<IncidentWitness>();
    public DbSet<IncidentAttachment> IncidentAttachments => Set<IncidentAttachment>();
    public DbSet<DisciplinaryCase> DisciplinaryCases => Set<DisciplinaryCase>();
    public DbSet<CaseIncident> CaseIncidents => Set<CaseIncident>();
    public DbSet<CaseAssignment> CaseAssignments => Set<CaseAssignment>();
    public DbSet<CaseHistory> CaseHistories => Set<CaseHistory>();
    public DbSet<NoticeToExplain> NoticeToExplains => Set<NoticeToExplain>();
    public DbSet<NoticeServiceRecord> NoticeServiceRecords => Set<NoticeServiceRecord>();
    public DbSet<EmployeeExplanation> EmployeeExplanations => Set<EmployeeExplanation>();
    public DbSet<InvestigationRecord> Investigations => Set<InvestigationRecord>();
    public DbSet<InvestigationFinding> InvestigationFindings => Set<InvestigationFinding>();
    public DbSet<InvestigationEvidence> InvestigationEvidence => Set<InvestigationEvidence>();
    public DbSet<NoticeOfDecision> NoticesOfDecision => Set<NoticeOfDecision>();
    public DbSet<DisciplinaryAction> DisciplinaryActions => Set<DisciplinaryAction>();
    public DbSet<DisciplinaryActionHistory> DisciplinaryActionHistories => Set<DisciplinaryActionHistory>();

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries<ConductPolicy>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            entry.Entity.Validate();
        }
        foreach (var entry in ChangeTracker.Entries<ConductPolicyVersion>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            entry.Entity.Validate();
        }
        foreach (var entry in ChangeTracker.Entries<ViolationCategory>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            entry.Entity.Validate();
        }
        foreach (var entry in ChangeTracker.Entries<PolicyOffense>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            entry.Entity.Validate();
        }
        foreach (var entry in ChangeTracker.Entries<IncidentReport>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            entry.Entity.Validate();
        }
        foreach (var entry in ChangeTracker.Entries<DisciplinaryCase>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            entry.Entity.Validate();
        }
        foreach (var entry in ChangeTracker.Entries<NoticeToExplain>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            entry.Entity.Validate();
        }
        foreach (var entry in ChangeTracker.Entries<InvestigationRecord>().Where(x => x.State is EntityState.Added or EntityState.Modified))
            entry.Entity.Validate();
        foreach (var entry in ChangeTracker.Entries<NoticeOfDecision>().Where(x => x.State is EntityState.Added or EntityState.Modified))
            entry.Entity.Validate();
        foreach (var entry in ChangeTracker.Entries<DisciplinaryAction>().Where(x => x.State is EntityState.Added or EntityState.Modified))
            entry.Entity.Validate();
        foreach (var entry in ChangeTracker.Entries<EmployeeRelationsReferenceRecord>()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Employee Relations reference records cannot be deleted.");
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            entry.Entity.Validate();
            if (!Database.IsRelational())
                entry.Property(x => x.RowVersion).CurrentValue = Guid.NewGuid().ToByteArray();
        }
        return await base.SaveChangesAsync(ct);
    }

    public override int SaveChanges() => SaveChangesAsync().GetAwaiter().GetResult();
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("EmployeeRelations");
        model.ApplyConfigurationsFromAssembly(typeof(EmployeeRelationsDbContext).Assembly);
    }
}
