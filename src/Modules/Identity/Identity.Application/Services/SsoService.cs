using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class SsoService(ISsoRepository store, IIdentityRepository identity, ISsoBrowser browser,
    AccountService accounts)
{
    public async Task<string?> BeginAsync(string providerKey, SsoSession? linkSession, CancellationToken ct)
    {
        if (linkSession is not null && !await ValidAsync(linkSession, ct)) return null;
        if (await store.ProviderAsync(providerKey, register: true, ct) is null) return null;
        return await browser.BeginAsync(providerKey, linkSession);
    }

    public async Task<LoginResponse?> CompleteAsync(CancellationToken ct)
    {
        if (await browser.TakeAsync() is { LinkSession: null } proof &&
            await store.ProviderAsync(proof.ProviderKey, register: false, ct) is { } provider &&
            UserExternalLogin.Accepts(provider, proof.Issuer, proof.Subject) &&
            await store.LoginAsync(provider.Id, proof.Issuer, proof.Subject, ct) is { } login)
        {
            // This records provider authentication only. Local session creation can still require MFA.
            login.RecordLogin();
            identity.Audit("SsoProviderAuthenticated", login.UserId);
            await identity.SaveAsync(ct);
            return await accounts.ExternalAsync(login.UserId, proof.ProviderKey, ct);
        }

        await FailedAsync("SsoLoginFailed", null, ct);
        return null;
    }

    public async Task<bool> CompleteLinkAsync(SsoSession current, CancellationToken ct)
    {
        if (await browser.TakeAsync() is not { } proof ||
            !proof.CanLink(current, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) ||
            !await ValidAsync(current, ct))
            return await FailedAsync("SsoLinkFailed", current.UserId, ct);

        return await AttachAsync(current.UserId, current.UserId, proof.ProviderKey, proof.Issuer,
            proof.Subject, provisioning: false, ct);
    }

    public async Task<bool> ProvisionAsync(SsoSession actor, Guid userId, string providerKey,
        ProvisionExternalLoginRequest request, CancellationToken ct)
    {
        if (userId == actor.UserId || !await ValidAsync(actor, ct))
            return await FailedAsync("SsoProvisionFailed", userId, ct);

        return await AttachAsync(actor.UserId, userId, providerKey, request.Issuer, request.Subject,
            provisioning: true, ct);
    }

    private async Task<bool> AttachAsync(Guid actorId, Guid userId, string key, string issuer, string subject,
        bool provisioning, CancellationToken ct)
    {
        if (userId != Guid.Empty && await store.ProviderAsync(key, register: provisioning, ct) is { } provider &&
            UserExternalLogin.Accepts(provider, issuer, subject) &&
            await store.LinkAsync(new UserExternalLogin(userId, provider, issuer, subject), actorId, provisioning, ct))
            return true;

        return await FailedAsync(provisioning ? "SsoProvisionFailed" : "SsoLinkFailed", userId, ct);
    }

    private async Task<bool> ValidAsync(SsoSession session, CancellationToken ct) =>
        session.IsRecent(DateTimeOffset.UtcNow.ToUnixTimeSeconds()) &&
        await accounts.ValidateAsync(session.UserId, session.SessionId, ct) is { MustChangePassword: false };

    private async Task<bool> FailedAsync(string action, Guid? userId, CancellationToken ct)
    {
        identity.Audit(action, userId);
        await identity.SaveAsync(ct);
        return false;
    }
}
