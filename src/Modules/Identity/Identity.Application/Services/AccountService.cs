using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class AccountService(IIdentityRepository repository, IPasswordService passwords,
    ITokenService tokens, IEmployeeDirectory employees, MfaService mfa, IdentitySettings settings,
    TimeProvider clock, ISsoRepository sso)
{
    private static readonly TimeSpan ActivityWriteInterval = TimeSpan.FromMinutes(1);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var normalized = request.Username.Trim().ToUpperInvariant();
        var user = await repository.FindAsync(normalized, ct);
        if (user is null)
        {
            passwords.VerifyDummy(request.Password);
            await FailedAsync("LoginFailed", null, ct);
            return null;
        }

        if (user.Credential is null)
        {
            passwords.VerifyDummy(request.Password);
            await FailedAsync("LoginFailed", user.Id, ct);
            return null;
        }

        var now = Now;
        var verified = passwords.Verify(user.Credential.PasswordHash, request.Password);
        if (!verified || !user.CanLogin(now))
        {
            if (!verified && user.CanLogin(now)) user.LoginFailed(now);
            await FailedAsync(user.Credential.LockoutEndAtUtc > now ? "LockedOut" : "LoginFailed", user.Id, ct);
            return null;
        }

        var employee = await ResolveEmployeeAsync(user, ct);
        if (user.EmployeeId.HasValue && employee is null)
        {
            await FailedAsync("EmployeeAccessDenied", user.Id, ct);
            return null;
        }

        // A verified password clears prior failures even when a second factor is still required.
        user.Credential.Unlock();
        var required = RequiresMfa(user);
        var challenge = await mfa.BeginAsync(user, "password", required, ct);
        if (challenge is not null) return challenge;

        user.LoginSucceeded(now);
        return await IssueSessionAsync(user, employee, "password", null, request.DeviceLabel, ct);
    }

    public async Task<LoginResponse?> AfterMfaAsync(Guid userId, string method, Guid securityStamp, CancellationToken ct)
    {
        var user = await repository.FindAsync(userId, ct);
        var now = Now;
        if (user is null || user.SecurityStamp != securityStamp || !user.CanLogin(now)) return null;

        var employee = await ResolveEmployeeAsync(user, ct);
        if (user.EmployeeId.HasValue && employee is null)
        {
            await FailedAsync("EmployeeAccessDenied", user.Id, ct);
            return null;
        }

        user.LoginSucceeded(now);
        return await IssueSessionAsync(user, employee, method, now, null, ct);
    }

    public async Task<LoginResponse?> ExternalAsync(Guid userId, string providerKey, CancellationToken ct)
    {
        var user = await repository.FindAsync(userId, ct);
        var now = Now;
        if (user is null || !user.CanLogin(now))
        {
            await FailedAsync("LoginFailed", userId, ct);
            return null;
        }

        var employee = await ResolveEmployeeAsync(user, ct);
        if (user.EmployeeId.HasValue && employee is null)
        {
            await FailedAsync("EmployeeAccessDenied", user.Id, ct);
            return null;
        }

        var required = RequiresMfa(user);
        var challenge = await mfa.BeginAsync(user, "oidc:" + providerKey, required, ct);
        if (challenge is not null) return challenge;

        user.LoginSucceeded(now);
        return await IssueSessionAsync(user, employee, "oidc:" + providerKey, null, null, ct);
    }

    public async Task<Profile?> ValidateAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var user = await repository.FindAsync(userId, ct);
        if (user is null) return null;
        var session = await repository.SessionAsync(sessionId, ct);
        if (session is null || session.UserId != userId) return null;

        var employee = await ResolveEmployeeAsync(user, ct);
        if (user.EmployeeId.HasValue && employee is null) return null;

        var now = Now;
        if (!await SessionValidAsync(user, session, employee, now, ct)) return null;

        if (now - session.LastActivityAtUtc >= ActivityWriteInterval)
        {
            await repository.TouchAsync(session, ct);
            if (!session.Valid(user, employee?.AccessStamp, now)) return null;
        }

        return Profile.From(user, employee?.DepartmentId);
    }

    public async Task<LoginResponse?> RefreshAsync(string? secret, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(secret) || secret.Length > 256)
        {
            await FailedAsync("RefreshFailed", null, ct);
            return null;
        }

        var refresh = await repository.RefreshAsync(tokens.Digest(secret), ct);
        if (refresh is null)
        {
            await FailedAsync("RefreshFailed", null, ct);
            return null;
        }

        var session = await repository.SessionAsync(refresh.UserSessionId, ct);
        var user = session is null ? null : await repository.FindAsync(session.UserId, ct);
        var now = Now;
        if (session is null || user is null)
        {
            refresh.RevokedAtUtc ??= now;
            await FailedAsync("RefreshFailed", null, ct);
            return null;
        }

        if (refresh.ConsumedAtUtc.HasValue)
        {
            repository.Audit("RefreshReuseDetected", user.Id);
            await repository.RevokeAsync(session.Id, null, "RefreshReuseDetected", ct);
            return null;
        }

        if (refresh.RevokedAtUtc.HasValue || refresh.ExpiresAtUtc <= now)
        {
            await FailedAsync("RefreshFailed", user.Id, ct);
            return null;
        }

        var employee = await ResolveEmployeeAsync(user, ct);
        if (!await SessionValidAsync(user, session, employee, now, ct))
        {
            refresh.RevokedAtUtc ??= now;
            await FailedAsync("RefreshFailed", user.Id, ct);
            return null;
        }

        var nextSecret = tokens.GenerateSecret();
        var replacement = new RefreshToken
        {
            UserSessionId = session.Id,
            TokenHash = tokens.Digest(nextSecret),
            CreatedAtUtc = now,
            ExpiresAtUtc = Earlier(now.AddMinutes(settings.RefreshMinutes), session.AbsoluteExpiresAtUtc)
        };
        refresh.ConsumedAtUtc = now;
        refresh.ReplacedByTokenId = replacement.Id;

        repository.Add(replacement);
        repository.Audit("TokenRefreshed", user.Id);

        if (!await repository.TryRotateAsync(ct))
        {
            repository.Audit("RefreshReuseDetected", user.Id);
            await repository.RevokeAsync(session.Id, null, "RefreshReuseDetected", ct);
            return null;
        }

        var token = tokens.Issue(session);
        return new(token.AccessToken, token.ExpiresUtc, Profile.From(user, employee?.DepartmentId))
        {
            RefreshSecret = nextSecret,
            RefreshExpiresUtc = replacement.ExpiresAtUtc
        };
    }

    public async Task LogoutAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        repository.Audit("Logout", userId);
        await repository.RevokeAsync(sessionId, userId, "Logout", ct);
    }

    public async Task LogoutAllAsync(Guid userId, CancellationToken ct)
    {
        var user = await repository.FindAsync(userId, ct) ?? throw new KeyNotFoundException();
        user.InvalidateSessions();
        repository.Audit("LogoutAll", user.Id);
        await repository.RevokeAllAsync(user.Id, user.Id, "LogoutAll", ct);
    }

    public async Task ChangePasswordAsync(Guid id, PasswordRequest request, CancellationToken ct)
    {
        var user = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        if (request.NewPassword is null || request.CurrentPassword is null)
            throw new ArgumentException("Provide the current and new password.");
        if (user.Credential is null)
        {
            passwords.VerifyDummy(request.CurrentPassword);
            throw new ArgumentException("Current password is incorrect.");
        }
        if (!passwords.Verify(user.Credential.PasswordHash, request.CurrentPassword))
        {
            repository.Audit("PasswordChangeFailed", id);
            await repository.SaveAsync(ct);
            throw new ArgumentException("Current password is incorrect.");
        }
        if (request.CurrentPassword == request.NewPassword)
            throw new ArgumentException("Choose a different password.");

        var hash = passwords.Hash(request.NewPassword);
        user.ChangePassword(hash);
        repository.Audit("PasswordChanged", id);
        await repository.SaveAsync(ct);
    }

    private async Task<bool> SessionValidAsync(User user, UserSession session, EmployeeAccess? employee,
        DateTime now, CancellationToken ct) =>
        (!user.EmployeeId.HasValue || employee is not null) &&
        (!RequiresMfa(user) || session.MfaSatisfiedAtUtc.HasValue) &&
        session.Valid(user, employee?.AccessStamp, now) && await ProviderActiveAsync(session, ct);

    private Task<bool> ProviderActiveAsync(UserSession session, CancellationToken ct) =>
        session.AuthenticationMethod.StartsWith("oidc:", StringComparison.Ordinal)
            ? sso.IsEnabledAsync(session.AuthenticationMethod[5..], ct) : Task.FromResult(true);

    private bool RequiresMfa(User user) =>
        settings.RequirePrivilegedMfa &&
        user.Assignments.Any(a => a.Scopes.Count > 0 && a.Role.IsActive &&
            (a.Role.IsSystemRole || a.Role.Permissions.Any(p => p.IsActive && PrivilegedPermissions.Contains(p.Code))));

    private static readonly HashSet<string> PrivilegedPermissions = new(StringComparer.Ordinal)
    {
        "identity.users.manage", "identity.roles.manage", "identity.grants.manage", "identity.mfa.manage",
        "identity.services.manage", "identity.sessions.manage", "identity.audit.read", "identity.audit.manage"
    };

    private Task<EmployeeAccess?> ResolveEmployeeAsync(User user, CancellationToken ct) =>
        user.EmployeeId is Guid id ? employees.ResolveUserAuthenticationAsync(user.Id, id, ct) : Task.FromResult<EmployeeAccess?>(null);

    private async Task<LoginResponse> IssueSessionAsync(User user, EmployeeAccess? employee,
        string authenticationMethod, DateTime? mfaSatisfiedAtUtc, string? deviceLabel, CancellationToken ct)
    {
        var now = Now;
        var session = new UserSession
        {
            UserId = user.Id,
            AuthenticatedAtUtc = now,
            LastActivityAtUtc = now,
            AbsoluteExpiresAtUtc = now.AddHours(settings.SessionHours),
            AuthenticationMethod = authenticationMethod,
            MfaSatisfiedAtUtc = mfaSatisfiedAtUtc,
            SecurityStampAtCreation = user.SecurityStamp,
            AccessVersion = user.AccessVersion(employee?.AccessStamp),
            DeviceLabel = string.IsNullOrWhiteSpace(deviceLabel) ? null : deviceLabel.Trim()
        };
        var secret = tokens.GenerateSecret();
        var refresh = new RefreshToken
        {
            UserSessionId = session.Id,
            TokenHash = tokens.Digest(secret),
            CreatedAtUtc = now,
            ExpiresAtUtc = Earlier(now.AddMinutes(settings.RefreshMinutes), session.AbsoluteExpiresAtUtc)
        };
        repository.Add(session);
        repository.Add(refresh);
        repository.Audit("LoginSucceeded", user.Id);
        await repository.SaveAsync(ct);

        var token = tokens.Issue(session);
        var profile = Profile.From(user, employee?.DepartmentId);
        return new(token.AccessToken, token.ExpiresUtc, profile)
        {
            RefreshSecret = secret,
            RefreshExpiresUtc = refresh.ExpiresAtUtc
        };
    }

    private async Task FailedAsync(string action, Guid? userId, CancellationToken ct)
    {
        repository.Audit(action, userId);
        await repository.SaveAsync(ct);
    }

    private static DateTime Earlier(DateTime first, DateTime second) => first < second ? first : second;
}
