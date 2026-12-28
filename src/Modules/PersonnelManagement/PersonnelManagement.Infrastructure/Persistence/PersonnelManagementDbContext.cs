using BuildingBlocks.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using PersonnelManagement.Domain;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PersonnelManagement.Infrastructure.Persistence;

public sealed class PersonnelManagementDbContext(
    DbContextOptions<PersonnelManagementDbContext> options,
    IHttpContextAccessor? http = null) : AuditedDbContext(options, http)
{
    public DbSet<ContractType> ContractTypes => Set<ContractType>();
    public DbSet<EmployeeMovementType> EmployeeMovementTypes => Set<EmployeeMovementType>();
    public DbSet<EmploymentContract> EmploymentContracts => Set<EmploymentContract>();
    public DbSet<EmploymentContractVersion> EmploymentContractVersions => Set<EmploymentContractVersion>();
    public DbSet<EmploymentContractAttachment> EmploymentContractAttachments => Set<EmploymentContractAttachment>();
    public DbSet<ContractApprovalReceipt> ContractApprovalReceipts => Set<ContractApprovalReceipt>();
    public DbSet<EmployeeMovement> EmployeeMovements => Set<EmployeeMovement>();
    public DbSet<EmployeeMovementChange> EmployeeMovementChanges => Set<EmployeeMovementChange>();
    public DbSet<EmployeeMovementAttachment> EmployeeMovementAttachments => Set<EmployeeMovementAttachment>();
    public DbSet<MovementApprovalReceipt> MovementApprovalReceipts => Set<MovementApprovalReceipt>();

    private bool saving;

    public override int SaveChanges() => SaveChangesAsync().GetAwaiter().GetResult();
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess, CancellationToken.None).GetAwaiter().GetResult();

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        if (saving) return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
        if (!acceptAllChangesOnSuccess) throw new NotSupportedException("Personnel writes require accepting saved changes.");
        return SaveChangesAsync(ct);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<EmploymentContractVersion>().Any(x => x.State != EntityState.Unchanged))
            throw new InvalidOperationException("Contract history is maintained automatically and is immutable.");
        var changed = ChangeTracker.Entries<EmploymentContract>()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        foreach (var entry in changed)
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Contracts must be cancelled, never deleted.");
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            if (entry.State == EntityState.Modified && entry.OriginalValues.GetValue<EmploymentContractStatus>(nameof(EmploymentContract.Status)) != EmploymentContractStatus.Draft)
            {
                var allowed = new HashSet<string> { nameof(EmploymentContract.Status), nameof(EmploymentContract.Version),
                    nameof(EmploymentContract.ApprovalRequestId), nameof(EmploymentContract.SignedDate),
                    nameof(EmploymentContract.SubmissionKey), nameof(EmploymentContract.SubmittedByUserId),
                    nameof(EmploymentContract.SignedByUserId), nameof(EmploymentContract.SignedAttachmentId),
                    nameof(EmploymentContract.ActivatedDate), nameof(EmploymentContract.TerminationDate),
                    nameof(EmploymentContract.TerminationReason), nameof(EmploymentContract.SupersededByContractId) };
                if (entry.Properties.Any(x => x.IsModified && !allowed.Contains(x.Metadata.Name)))
                    throw new InvalidOperationException("Finalized contract terms are immutable.");
            }
            entry.Entity.Validate();
            if (entry.State == EntityState.Modified && entry.Entity.Version <= entry.OriginalValues.GetValue<int>(nameof(EmploymentContract.Version)))
                entry.Property(x => x.Version).CurrentValue = entry.OriginalValues.GetValue<int>(nameof(EmploymentContract.Version)) + 1;
        }
        foreach (var entry in ChangeTracker.Entries<EmploymentContractAttachment>().Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var attachment = entry.Entity;
            var parent = changed.SingleOrDefault(x => x.Entity.Id == attachment.ContractId && x.Entity.CompanyId == attachment.CompanyId);
            if (parent is null || parent.Entity.Status is not (EmploymentContractStatus.Draft or EmploymentContractStatus.Approved) ||
                (entry.State == EntityState.Modified && !parent.Entity.IsDraft) || entry.State == EntityState.Deleted ||
                (entry.State == EntityState.Modified && (entry.Properties.Any(x => x.IsModified && x.Metadata.Name != nameof(EmploymentContractAttachment.IsRemoved)) ||
                    entry.OriginalValues.GetValue<bool>(nameof(EmploymentContractAttachment.IsRemoved)) || !attachment.IsRemoved)))
                throw new InvalidOperationException("Attachments can only be added or removed with a draft contract revision.");
        }
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        json.Converters.Add(new JsonStringEnumConverter());
        foreach (var entry in changed)
        {
            var contract = entry.Entity;
            var attachmentIds = await EmploymentContractAttachments.AsNoTracking()
                .Where(x => x.CompanyId == contract.CompanyId && x.ContractId == contract.Id && !x.IsRemoved).Select(x => x.Id).ToListAsync(ct);
            foreach (var attachment in ChangeTracker.Entries<EmploymentContractAttachment>().Where(x => x.Entity.ContractId == contract.Id))
            {
                attachmentIds.Remove(attachment.Entity.Id);
                if (!attachment.Entity.IsRemoved) attachmentIds.Add(attachment.Entity.Id);
            }
            // Do not leak private storage keys into public history DTOs.
            EmploymentContractVersions.Add(new EmploymentContractVersion
            {
                CompanyId = contract.CompanyId, ContractId = contract.Id, Version = contract.Version,
                RecordedByUserId = Actor,
                SnapshotJson = JsonSerializer.Serialize(new
                {
                    Contract = new
                    {
                        contract.Id, contract.CompanyId, contract.ContractNumber, contract.EmployeeId,
                        contract.ContractTypeId, contract.StartDate, contract.EndDate, contract.ProbationStartDate,
                        contract.ProbationEndDate, contract.Notes, contract.SignedDate, contract.DepartmentId,
                        contract.PositionId, contract.JobTitle, contract.Terms, contract.Remarks,
                        contract.PreviousContractId, contract.IsPrimary, contract.Kind, contract.Version, contract.Status,
                        contract.SubmissionKey, contract.SubmittedByUserId, contract.ApprovalRequestId, contract.SignedByUserId,
                        contract.SignedAttachmentId, contract.ActivatedDate, contract.TerminationDate,
                        contract.TerminationReason, contract.SupersededByContractId
                    },
                    AttachmentIds = attachmentIds
                }, json)
            });
            if (!Database.IsRelational()) entry.Property(x => x.RowVersion).CurrentValue = Guid.NewGuid().ToByteArray();
        }
        foreach (var entry in ChangeTracker.Entries<EmployeeMovement>().Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Employee movements must be cancelled, never deleted.");
            if (entry.State == EntityState.Modified && entry.Property(x => x.CompanyId).IsModified)
                throw new InvalidOperationException("Company ownership is immutable.");
            if (entry.State == EntityState.Modified && entry.OriginalValues.GetValue<EmployeeMovementStatus>(nameof(EmployeeMovement.Status)) != EmployeeMovementStatus.Draft)
            {
                var allowed = new HashSet<string>
                {
                    nameof(EmployeeMovement.Status), nameof(EmployeeMovement.Version),
                    nameof(EmployeeMovement.SubmissionKey), nameof(EmployeeMovement.SubmittedByUserId),
                    nameof(EmployeeMovement.SubmittedAtUtc), nameof(EmployeeMovement.ApprovalRequestId),
                    nameof(EmployeeMovement.ApprovedAtUtc), nameof(EmployeeMovement.ExecutedDate),
                    nameof(EmployeeMovement.ExecutedAtUtc), nameof(EmployeeMovement.DestinationEmployeeId),
                    nameof(EmployeeMovement.DestinationSetupRequired), nameof(EmployeeMovement.DestinationSetupNotes),
                    nameof(EmployeeMovement.FailureReason)
                };
                if (entry.Properties.Any(x => x.IsModified && !allowed.Contains(x.Metadata.Name)))
                    throw new InvalidOperationException("Submitted or finalized employee movements are immutable.");
            }
            if (entry.State == EntityState.Modified && entry.Entity.Version <= entry.OriginalValues.GetValue<int>(nameof(EmployeeMovement.Version)))
                entry.Property(x => x.Version).CurrentValue = entry.OriginalValues.GetValue<int>(nameof(EmployeeMovement.Version)) + 1;
            if (!Database.IsRelational()) entry.Property(x => x.RowVersion).CurrentValue = Guid.NewGuid().ToByteArray();
        }
        foreach (var entry in ChangeTracker.Entries<EmployeeMovementAttachment>().Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            var attachment = entry.Entity;
            var parent = ChangeTracker.Entries<EmployeeMovement>()
                .SingleOrDefault(x => x.Entity.Id == attachment.MovementId && x.Entity.CompanyId == attachment.CompanyId);
            if (parent is null || !parent.Entity.IsDraft || entry.State == EntityState.Deleted ||
                (entry.State == EntityState.Modified && (entry.Properties.Any(x => x.IsModified && x.Metadata.Name != nameof(EmployeeMovementAttachment.IsRemoved)) ||
                    entry.OriginalValues.GetValue<bool>(nameof(EmployeeMovementAttachment.IsRemoved)) || !attachment.IsRemoved)))
                throw new InvalidOperationException("Movement attachments can only be added or removed with a draft movement revision.");
        }
        saving = true;
        try { return await base.SaveChangesAsync(ct); }
        finally { saving = false; }
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("PersonnelManagement");
        model.ApplyConfigurationsFromAssembly(typeof(PersonnelManagementDbContext).Assembly);
    }
}
