using System.Data;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

internal sealed class SsoRepository(IdentityDbContext db, IIdentityRepository identity, SsoProviders providers)
    : ISsoRepository
{
    public async Task<bool> IsEnabledAsync(string providerKey, CancellationToken ct) =>
        await ProviderAsync(providerKey, register: false, ct) is not null;

    public async Task<ExternalIdentityProvider?> ProviderAsync(string providerKey, bool register, CancellationToken ct)
    {
        if (!providers.TryGetValue(providerKey, out var config)) return null;
        var provider = await db.Set<ExternalIdentityProvider>().AsNoTracking()
            .SingleOrDefaultAsync(p => p.ProviderKey == providerKey, ct);

        if (provider is null && register)
        {
            // Only deployment configuration can create a provider. Never silently re-enable or
            // repoint an existing registration when configuration changes.
            provider = new ExternalIdentityProvider
            {
                ProviderKey = providerKey, Name = config.Name, Authority = config.Authority,
                ClientId = config.ClientId, SecretReference = config.SecretReference, IsEnabled = true
            };
            db.Add(provider);
            await identity.SaveAsync(ct);
        }

        return provider is { IsEnabled: true } && provider.ProviderKey == providerKey &&
            provider.Authority == config.Authority && provider.ClientId == config.ClientId &&
            provider.SecretReference == config.SecretReference ? provider : null;
    }

    public Task<UserExternalLogin?> LoginAsync(Guid providerId, string issuer, string subject, CancellationToken ct) =>
        db.Set<UserExternalLogin>().SingleOrDefaultAsync(l => l.ExternalIdentityProviderId == providerId &&
            l.Issuer == issuer && l.Subject == subject, ct);

    public async Task<bool> LinkAsync(UserExternalLogin login, Guid actorId, bool provisioning, CancellationToken ct)
    {
        // Keep role assignment, credential checks and ownership unchanged through the insert.
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var target = await identity.FindAsync(login.UserId, ct);
        if (target is null || !await db.Set<ExternalIdentityProvider>().AnyAsync(p =>
            p.Id == login.ExternalIdentityProviderId && p.IsEnabled && p.Authority == login.Issuer, ct))
            return false;

        var logins = db.Set<UserExternalLogin>();
        var used = await logins.AnyAsync(l => (l.Issuer == login.Issuer && l.Subject == login.Subject) ||
            (l.UserId == login.UserId && l.ExternalIdentityProviderId == login.ExternalIdentityProviderId), ct);
        if (!SsoLinkPolicy.CanAttach(target, actorId, provisioning,
            provisioning && await db.Set<UserRole>().AnyAsync(r => r.UserId == target.Id, ct),
            provisioning && await db.Set<UserPasswordCredential>().AnyAsync(c => c.UserId == target.Id, ct),
            provisioning && await logins.AnyAsync(l => l.UserId == target.Id, ct), used))
            return false;

        target.InvalidateSessions();
        logins.Add(login);
        identity.Audit(provisioning ? "SsoProvisioned" : "SsoLinked", target.Id);
        await identity.SaveAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }
}
