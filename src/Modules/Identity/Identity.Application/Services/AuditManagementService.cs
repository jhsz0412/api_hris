using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class AuditManagementService(IIdentityRepository repository, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private static AuditRetentionResponse Describe(AuditRetentionPolicy policy) =>
        new(policy.IsEnabled, policy.RetentionValue, policy.RetentionUnit,
            policy.LastCleanedAtUtc, policy.LastDeletedCount, policy.UpdatedAtUtc, policy.RowVersion);

    private static void Require(CurrentAccess actor, string permission)
    {
        if (!actor.SessionId.HasValue || !actor.HasGlobal(permission)) throw new UnauthorizedAccessException();
    }

    private static void ValidateRetention(int value, AuditRetentionUnit unit)
    {
        var max = unit switch
        {
            AuditRetentionUnit.Days => 3650,
            AuditRetentionUnit.Months => 120,
            AuditRetentionUnit.Years => 10,
            _ => 0
        };
        if (max == 0) throw new ArgumentException("Unknown retention unit.");
        if (value < 1 || value > max)
            throw new ArgumentException(unit switch
            {
                AuditRetentionUnit.Days => "Days must be between 1 and 3650.",
                AuditRetentionUnit.Months => "Months must be between 1 and 120.",
                _ => "Years must be between 1 and 10."
            });
    }

    private static void CheckVersion(byte[] current, byte[]? expected)
    {
        if (current.Length > 0 && (expected is null || !expected.SequenceEqual(current)))
            throw new StaleUserException();
    }

    private async Task<AuditRetentionPolicy> GetOrCreatePolicyAsync(CancellationToken ct)
    {
        var policy = await repository.AuditRetentionPolicyAsync(ct);
        if (policy is not null) return policy;
        policy = new AuditRetentionPolicy();
        repository.Add(policy);
        await repository.SaveAsync(ct);
        return policy;
    }

    public async Task<AuditRetentionResponse> GetRetentionAsync(CancellationToken ct) =>
        Describe(await GetOrCreatePolicyAsync(ct));

    public async Task<AuditRetentionResponse> UpdateRetentionAsync(CurrentAccess actor,
        UpdateAuditRetentionRequest request, CancellationToken ct)
    {
        Require(actor, "identity.audit.manage");
        var policy = await GetOrCreatePolicyAsync(ct);
        CheckVersion(policy.RowVersion, request.RowVersion);
        var unit = request.Unit!.Value;
        var value = request.Value!.Value;
        ValidateRetention(value, unit);
        policy.Update(request.IsEnabled!.Value, value, unit, actor.Id, Now);
        await repository.SaveAsync(ct);
        return Describe(policy);
    }

    public async Task DeleteEntryAsync(CurrentAccess actor, Guid id, CancellationToken ct)
    {
        Require(actor, "identity.audit.manage");
        var entry = await repository.FindAuditEntryAsync(id, ct) ?? throw new KeyNotFoundException();
        repository.Remove(entry);
        repository.Audit("AuditEntryDeleted", null, $"Deleted {entry.EventType} entry {entry.Id}");
        await repository.SaveAsync(ct);
    }

    public async Task<AuditPurgeResult> PurgeAsync(CurrentAccess actor, PurgeAuditRequest request, CancellationToken ct)
    {
        Require(actor, "identity.audit.manage");
        var unit = request.Unit!.Value;
        var value = request.Value!.Value;
        ValidateRetention(value, unit);
        var cutoff = AuditRetentionPolicy.Cutoff(Now, value, unit);
        var deleted = await repository.PurgeAuditAsync(cutoff, false, ct);
        repository.Audit("AuditLogPurged", null, $"Deleted {deleted} entries older than {value} {unit}");
        await repository.SaveAsync(ct);
        return new AuditPurgeResult(deleted, cutoff);
    }

    public async Task<AuditPurgeResult> PurgeAllAsync(CurrentAccess actor, CancellationToken ct)
    {
        Require(actor, "identity.audit.manage");
        var deleted = await repository.PurgeAuditAsync(null, true, ct);
        repository.Audit("AuditLogPurged", null, $"Deleted all {deleted} entries");
        await repository.SaveAsync(ct);
        return new AuditPurgeResult(deleted, null);
    }
}
