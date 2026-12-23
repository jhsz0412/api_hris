using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace Identity.Infrastructure.Security;

public sealed class PasswordService : IPasswordService
{
    private readonly PasswordHasher<string> hasher = new();
    private readonly string dummyHash;

    public PasswordService() => dummyHash = Hash(Guid.NewGuid().ToString());

    public string Hash(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 12 or > 256)
            throw new ArgumentException("Password must contain 12 to 256 characters.");
        return hasher.HashPassword(string.Empty, password);
    }

    public bool Verify(string hash, string password) =>
        hasher.VerifyHashedPassword(string.Empty, hash, password) != PasswordVerificationResult.Failed;

    public void VerifyDummy(string password) => Verify(dummyHash, password);
}
