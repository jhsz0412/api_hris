using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace BuildingBlocks.Infrastructure;

public sealed class AuditEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? CompanyId { get; init; }
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
    public Guid? ActorUserId { get; init; }
    public required string Entity { get; init; }
    public required string RecordKey { get; init; }
    public required string Action { get; init; }
    public string? Fields { get; init; }
}

public abstract class AuditedDbContext(DbContextOptions options, IHttpContextAccessor? http) : DbContext(options)
{
    public DbSet<AuditEntry> AuditLogs => Set<AuditEntry>();
    public Guid? Actor => Guid.TryParse(http?.HttpContext?.User.FindFirst("sub")?.Value, out var id) ? id : null;

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries().Where(e => e.Entity is not AuditEntry &&
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            var prefix = entry.State == EntityState.Added ? "Created" : "Updated";
            if (entry.Metadata.FindProperty(prefix + "AtUtc") is not null)
            {
                entry.Property(prefix + "AtUtc").CurrentValue = now;
                entry.Property(prefix + "ByUserId").CurrentValue = Actor;
            }
            // Persist identifiers and changed field names only, never password hashes, stamps or HR values.
            AuditLogs.Add(new AuditEntry
            {
                CompanyId = entry.Metadata.FindProperty("CompanyId") is not null
                    ? entry.Property("CompanyId").CurrentValue as Guid?
                    : http?.HttpContext?.Items["CompanyId"] as Guid?,
                ActorUserId = Actor,
                Entity = entry.Metadata.ShortName(),
                RecordKey = string.Join("/", entry.Properties.Where(p => p.Metadata.IsPrimaryKey()).Select(p => p.CurrentValue)),
                Action = entry.State.ToString(),
                Fields = string.Join(",", entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name))
            });
        }
        return base.SaveChangesAsync(ct);
    }
}
