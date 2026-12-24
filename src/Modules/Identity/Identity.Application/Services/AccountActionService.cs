using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class AccountActionService(IIdentityRepository repository, IAccountActionStore actions,
    IAccountActionEmail email, IPasswordService passwords, TimeProvider clock)
{
    public bool DeliveryEnabled => email.DeliveryEnabled;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task SendRecoveryAsync(string address, CancellationToken ct)
    {
        if (!DeliveryEnabled) return;
        var user = await actions.FindByEmailAsync(address.Trim().ToUpperInvariant(), ct);
        if (user is null || !Eligible(user, AccountActionPurpose.ResetPassword))
        {
            repository.Audit("PasswordRecoveryIgnored", null);
            await repository.SaveAsync(ct);
            return;
        }
        await SendAsync(user, AccountActionPurpose.ResetPassword, ct);
    }

    public Task<bool> SendInvitationAsync(User user, CancellationToken ct) =>
        SendAsync(user, AccountActionPurpose.AcceptInvitation, ct);

    public Task<bool> SendVerificationAsync(User user, CancellationToken ct) =>
        SendAsync(user, AccountActionPurpose.VerifyEmail, ct);

    public async Task<bool> ResendVerificationAsync(Guid userId, CancellationToken ct)
    {
        var user = await repository.FindAsync(userId, ct);
        return user is not null && await SendVerificationAsync(user, ct);
    }

    private async Task<bool> SendAsync(User user, AccountActionPurpose purpose, CancellationToken ct)
    {
        if (!DeliveryEnabled || !Eligible(user, purpose)) return false;
        var (token, secret) = actions.Issue(user, purpose, Now);
        repository.Audit($"{purpose}LinkCreated", user.Id);
        await repository.SaveAsync(ct);
        try
        {
            await email.SendAsync(user.Email!, purpose, secret, ct);
            return true;
        }
        catch (Exception)
        {
            // Provider errors can contain addresses or message bodies. Record only the outcome.
            token.Revoke(Now);
            repository.Audit($"{purpose}DeliveryFailed", user.Id);
            await actions.TryCommitAsync(CancellationToken.None);
            ct.ThrowIfCancellationRequested();
            return false;
        }
    }

    private static bool Eligible(User user, AccountActionPurpose purpose) =>
        user.IsActive && !string.IsNullOrWhiteSpace(user.Email) && purpose switch
        {
            AccountActionPurpose.ResetPassword => user.Credential is not null && user.EmailConfirmedAtUtc.HasValue,
            AccountActionPurpose.VerifyEmail => !user.EmailConfirmedAtUtc.HasValue,
            AccountActionPurpose.AcceptInvitation => user.Credential is null,
            _ => false
        };

    public Task<bool> ResetPasswordAsync(string token, string newPassword, CancellationToken ct) =>
        CompleteAsync(token, AccountActionPurpose.ResetPassword, newPassword, ct);

    public Task<bool> AcceptInvitationAsync(string token, string newPassword, CancellationToken ct) =>
        CompleteAsync(token, AccountActionPurpose.AcceptInvitation, newPassword, ct);

    public Task<bool> VerifyEmailAsync(string token, CancellationToken ct) =>
        CompleteAsync(token, AccountActionPurpose.VerifyEmail, null, ct);

    private async Task<bool> CompleteAsync(string secret, AccountActionPurpose purpose, string? newPassword,
        CancellationToken ct)
    {
        var token = await actions.FindAsync(secret, ct);
        var user = token is null ? null : await repository.FindAsync(token.UserId, ct);
        var now = Now;
        if (token is null || user is null || !Eligible(user, purpose) ||
            !token.TryConsume(user.Id, user.SecurityStamp, purpose, now))
        {
            repository.Audit($"{purpose}Failed", user?.Id);
            await repository.SaveAsync(ct);
            return false;
        }

        if (purpose is AccountActionPurpose.ResetPassword or AccountActionPurpose.AcceptInvitation)
        {
            user.ChangePassword(passwords.Hash(newPassword!));
            if (user.SecurityStamp == token.SecurityStampAtCreation) user.InvalidateSessions();
        }
        if (purpose is AccountActionPurpose.VerifyEmail or AccountActionPurpose.AcceptInvitation)
            user.ConfirmEmail();

        await actions.RevokeOthersAsync(token, now, ct);
        repository.Audit($"{purpose}Succeeded", user.Id);
        if (await actions.TryCommitAsync(ct)) return true;

        repository.Audit($"{purpose}Failed", user.Id);
        await repository.SaveAsync(ct);
        return false;
    }
}
