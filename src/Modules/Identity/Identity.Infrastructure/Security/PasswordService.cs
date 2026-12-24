using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace Identity.Infrastructure.Security;

public sealed class PasswordService : IPasswordService
{
    private readonly PasswordHasher<string> hasher = new();
    private readonly string dummyHash;

    private readonly IdentitySettings settings;

    public PasswordService(IdentitySettings? options = null)
    {
        settings = options ?? new IdentitySettings();
        dummyHash = hasher.HashPassword(string.Empty, Guid.NewGuid().ToString());
    }

    public string Hash(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < settings.MinimumPasswordLength || password.Length > settings.MaximumPasswordLength)
            throw new ArgumentException($"Password must contain {settings.MinimumPasswordLength} to {settings.MaximumPasswordLength} characters.");
        return hasher.HashPassword(string.Empty, password);
    }

    public bool Verify(string hash, string password) =>
        hasher.VerifyHashedPassword(string.Empty, hash, password) != PasswordVerificationResult.Failed;

    public void VerifyDummy(string password) => Verify(dummyHash, password);
}
