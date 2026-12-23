using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class AccountService(IIdentityRepository repository, IPasswordService passwords, ITokenService tokens, IEmployeeDirectory employees)
{
    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await repository.FindAsync(request.Username.Trim().ToUpperInvariant(), ct);
        if (user is null)
        {
            passwords.VerifyDummy(request.Password);
            repository.Audit("LoginFailed", null);
            await repository.SaveAsync(ct);
            return null;
        }
        var now = DateTime.UtcNow;
        var verified = passwords.Verify(user.PasswordHash, request.Password);
        if (!verified || !user.CanLogin(now))
        {
            if (!verified && user.CanLogin(now)) user.LoginFailed(now);
            repository.Audit(user.LockoutEndAtUtc > now ? "LockedOut" : "LoginFailed", user.Id);
            await repository.SaveAsync(ct);
            return null;
        }
        var employee = user.EmployeeId is Guid id ? await employees.ResolveAsync(id, ct) : null;
        if (user.EmployeeId.HasValue && employee is null)
        {
            repository.Audit("EmployeeAccessDenied", user.Id);
            await repository.SaveAsync(ct);
            return null;
        }
        user.LoginSucceeded(now);
        repository.Audit("LoginSucceeded", user.Id);
        await repository.SaveAsync(ct);
        return tokens.Issue(user, employee);
    }

    public async Task<Profile?> ValidateAsync(Guid id, Guid tokenId, string? version, CancellationToken ct)
    {
        var user = await repository.FindAsync(id, ct);
        if (user is null || !user.CanLogin(DateTime.UtcNow) ||
            await repository.IsRevokedAsync(tokenId, ct)) return null;

        var employee = user.EmployeeId is Guid linked ? await employees.ResolveAsync(linked, ct) : null;
        if (user.EmployeeId.HasValue && employee is null || user.AccessVersion(employee?.AccessStamp) != version) return null;
        return Profile.From(user, employee?.DepartmentId);
    }

    public async Task LogoutAsync(Guid tokenId, DateTime expiresUtc, CancellationToken ct)
    {
        repository.Audit("Logout", null);
        repository.Add(new RevokedToken { Id = tokenId, ExpiresUtc = expiresUtc });
        await repository.SaveAsync(ct);
    }

    public async Task ChangePasswordAsync(Guid id, PasswordRequest request, CancellationToken ct)
    {
        var user = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        if (!passwords.Verify(user.PasswordHash, request.CurrentPassword))
            throw new ArgumentException("Current password is incorrect.");
        if (request.CurrentPassword == request.NewPassword)
            throw new ArgumentException("Choose a different password.");
        repository.Audit("PasswordChanged", id);
        user.ChangePassword(passwords.Hash(request.NewPassword));
        await repository.SaveAsync(ct);
    }
}
