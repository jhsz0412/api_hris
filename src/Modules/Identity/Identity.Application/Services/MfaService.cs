using System.Security.Cryptography;
using System.Text;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class MfaService(IIdentityRepository identity, IMfaRepository repository,
    IMfaAuthenticator authenticator, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<LoginResponse?> BeginAsync(User user, string method, bool required, CancellationToken ct)
    {
        var enrolled = (await repository.MethodAsync(user.Id, ct))?.IsEnabled == true;
        if (!enrolled && !required) return null;

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var purpose = enrolled ? MfaPurpose.SignIn : MfaPurpose.RequiredEnrollment;
        identity.Add(NewChallenge(user, purpose, method, Hash(token)));
        if (!await repository.SaveOutcomeAsync(enrolled ? "MfaChallenge" : "MfaEnrollmentChallenge", user.Id, true, ct))
            throw new InvalidOperationException("Restart sign-in.");
        return LoginResponse.Challenge(token, !enrolled);
    }

    public async Task<(Guid UserId, string Method, Guid SecurityStamp)?> VerifyAsync(
        string? challengeToken, string? code, CancellationToken ct)
    {
        var challenge = await FindChallengeAsync(challengeToken, ct);
        var user = challenge is null ? null : await identity.FindAsync(challenge.UserId, ct);
        var now = Now;
        if (challenge is null || user is null || !challenge.CanUse(user, MfaPurpose.SignIn, now))
        {
            await repository.SaveOutcomeAsync("MfaVerify", challenge?.UserId, false, ct);
            return null;
        }

        var method = await repository.MethodAsync(user.Id, ct);
        var recovery = code is { Length: 32 };
        var verified = false;
        if (method is { IsEnabled: true, ProtectedSecret: not null })
        {
            if (recovery)
            {
                var hash = RecoveryHash(user.Id, code!);
                var match = (await repository.UnusedCodesAsync(user.Id, ct)).SingleOrDefault(x => x.CodeHash == hash);
                match?.Use(now);
                verified = match is not null;
            }
            else if (code is { Length: 6 } &&
                authenticator.Match(user.Id, method.ProtectedSecret, code, now) is long step)
            {
                verified = method.TryUse(step, now);
            }
        }

        if (verified) challenge.Complete(now);
        else challenge.Fail(now);
        if (!await repository.SaveOutcomeAsync(recovery ? "MfaRecovery" : "MfaVerify", user.Id, verified, ct))
            return null;
        return (user.Id, challenge.PrimaryMethod, challenge.SecurityStamp);
    }

    public async Task<MfaEnrollment?> StartAsync(string? challengeToken, MfaSession? session, CancellationToken ct)
    {
        var enrollment = await EnrollmentAsync(challengeToken, session, true, ct);
        if (enrollment is not { } context || context.Challenge.PendingProtectedSecret is not null)
        {
            await repository.SaveOutcomeAsync("MfaEnrollStart", enrollment?.User.Id ?? session?.UserId, false, ct);
            return null;
        }

        var (result, secret) = authenticator.Create(context.User.Id, context.User.Username);
        context.Challenge.StartEnrollment(secret);
        return await repository.SaveOutcomeAsync("MfaEnrollStart", context.User.Id, true, ct) ? result : null;
    }

    public async Task<MfaRecoveryCodes?> ConfirmAsync(string? challengeToken, MfaSession? session,
        string? code, CancellationToken ct)
    {
        var enrollment = await EnrollmentAsync(challengeToken, session, false, ct);
        var now = Now;
        if (enrollment is not { } context || context.Challenge.PendingProtectedSecret is not string secret)
        {
            await repository.SaveOutcomeAsync("MfaEnrollConfirm", enrollment?.User.Id ?? session?.UserId, false, ct);
            return null;
        }

        var (user, challenge, method) = context;
        if (code is not { Length: 6 } || authenticator.Match(user.Id, secret, code, now) is not long step)
        {
            challenge.Fail(now);
            await repository.SaveOutcomeAsync("MfaEnrollConfirm", user.Id, false, ct);
            return null;
        }

        var action = method?.IsEnabled == true ? "MfaReplace" : "MfaEnrollConfirm";
        if (method is null)
        {
            method = new UserMfaMethod { UserId = user.Id };
            identity.Add(method);
        }
        method.Confirm(secret, step, now);
        challenge.Complete(now);
        return await RotateCodesAsync(user, action, ct);
    }

    public async Task<MfaRecoveryCodes?> RegenerateAsync(MfaSession? session, CancellationToken ct)
    {
        var user = await RecentUserAsync(session, ct);
        if (user is null || session?.MfaSatisfied != true || (await repository.MethodAsync(user.Id, ct))?.IsEnabled != true)
        {
            await repository.SaveOutcomeAsync("MfaRecoveryRegenerate", session?.UserId, false, ct);
            return null;
        }
        return await RotateCodesAsync(user, "MfaRecoveryRegenerate", ct);
    }

    public async Task<bool> RemoveAsync(MfaSession? session, CancellationToken ct)
    {
        var user = await RecentUserAsync(session, ct);
        if (user is null || session?.MfaSatisfied != true)
            return await repository.SaveOutcomeAsync("MfaRemove", session?.UserId, false, ct);
        return await RevokeAsync(user, "MfaRemove", ct);
    }

    public async Task<bool> AdminResetAsync(MfaSession? actor, Guid targetId, CancellationToken ct)
    {
        var admin = await RecentUserAsync(actor, ct);
        var target = admin is null || admin.Id == targetId || targetId == AdministrationService.AdministratorId
            ? null : await identity.FindAsync(targetId, ct);
        if (target is null || target.Assignments.Any(x => x.Role.IsSystemRole))
            return await repository.SaveOutcomeAsync("MfaAdminReset", targetId, false, ct);
        return await RevokeAsync(target, "MfaAdminReset", ct);
    }

    private async Task<bool> RevokeAsync(User user, string action, CancellationToken ct)
    {
        var method = await repository.MethodAsync(user.Id, ct);
        if (method?.IsEnabled != true)
            return await repository.SaveOutcomeAsync(action, user.Id, false, ct);

        method.Revoke(Now);
        await RevokeCodesAsync(user.Id, ct);
        user.InvalidateSessions();
        return await repository.SaveOutcomeAsync(action, user.Id, true, ct);
    }

    private async Task<MfaRecoveryCodes?> RotateCodesAsync(User user, string action, CancellationToken ct)
    {
        await RevokeCodesAsync(user.Id, ct);
        var codes = new string[10];
        for (var i = 0; i < codes.Length; i++)
        {
            codes[i] = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            identity.Add(new MfaRecoveryCode { UserId = user.Id, CodeHash = RecoveryHash(user.Id, codes[i]) });
        }
        user.InvalidateSessions();
        return await repository.SaveOutcomeAsync(action, user.Id, true, ct) ? new(codes) : null;
    }

    private async Task RevokeCodesAsync(Guid userId, CancellationToken ct)
    {
        foreach (var code in await repository.UnusedCodesAsync(userId, ct)) code.Revoke(Now);
    }

    private async Task<(User User, AuthenticationChallenge Challenge, UserMfaMethod? Method)?> EnrollmentAsync(
        string? token, MfaSession? session, bool start, CancellationToken ct)
    {
        // A supplied token always selects the forced flow. Never fall back to a bearer on a bad token.
        if (token is not null)
        {
            var pending = await FindChallengeAsync(token, ct);
            if (pending is null || await identity.FindAsync(pending.UserId, ct) is not { } owner ||
                !pending.CanUse(owner, MfaPurpose.RequiredEnrollment, Now)) return null;
            var existing = await repository.MethodAsync(owner.Id, ct);
            return existing?.IsEnabled == true ? null : (owner, pending, existing);
        }

        if (session is null || await RecentUserAsync(session, ct) is not { } user) return null;
        var method = await repository.MethodAsync(user.Id, ct);
        if (method?.IsEnabled == true && !session.MfaSatisfied) return null;

        // Only the session that started optional enrollment may confirm it.
        var hash = Hash($"session:{user.Id:N}:{session.SessionId:N}");
        var challenge = await repository.ChallengeAsync(hash, ct);
        if (start && challenge is null)
        {
            challenge = NewChallenge(user, MfaPurpose.SessionEnrollment, "session", hash);
            identity.Add(challenge);
        }
        if (challenge is null || !challenge.CanUse(user, MfaPurpose.SessionEnrollment, Now)) return null;
        return (user, challenge, method);
    }

    private async Task<User?> RecentUserAsync(MfaSession? session, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (session is null || session.SessionId == Guid.Empty || session.AuthTime > now.ToUnixTimeSeconds() ||
            session.AuthTime <= now.Subtract(Lifetime).ToUnixTimeSeconds()) return null;
        var user = await identity.FindAsync(session.UserId, ct);
        return user?.CanLogin(now.UtcDateTime) == true ? user : null;
    }

    private AuthenticationChallenge NewChallenge(User user, MfaPurpose purpose, string method, string hash) =>
        new()
        {
            UserId = user.Id, SecurityStamp = user.SecurityStamp, Purpose = purpose,
            PrimaryMethod = method, ChallengeTokenHash = hash, ExpiresAtUtc = Now.Add(Lifetime)
        };

    private async Task<AuthenticationChallenge?> FindChallengeAsync(string? token, CancellationToken ct) =>
        token is { Length: 64 } ? await repository.ChallengeAsync(Hash(token), ct) : null;

    private static string RecoveryHash(Guid userId, string code) => Hash($"recovery:{userId:N}:{code.ToUpperInvariant()}");
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
