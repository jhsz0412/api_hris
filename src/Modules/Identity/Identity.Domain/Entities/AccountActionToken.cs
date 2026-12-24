namespace Identity.Domain.Entities;

public enum AccountActionPurpose
{
    ResetPassword = 1,
    VerifyEmail = 2,
    AcceptInvitation = 3
}

public sealed class AccountActionToken
{
    private AccountActionToken() { }

    public AccountActionToken(Guid userId, Guid securityStamp, AccountActionPurpose purpose,
        string tokenHash, DateTime now, TimeSpan lifetime)
    {
        if (userId == Guid.Empty || securityStamp == Guid.Empty || !Enum.IsDefined(purpose) ||
            tokenHash.Length != 64 || now.Kind != DateTimeKind.Utc || lifetime <= TimeSpan.Zero)
            throw new ArgumentException("Invalid account action token.");
        UserId = userId;
        SecurityStampAtCreation = securityStamp;
        Purpose = purpose;
        TokenHash = tokenHash;
        CreatedAtUtc = now;
        ExpiresAtUtc = now.Add(lifetime);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid UserId { get; private set; }
    public AccountActionPurpose Purpose { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? ConsumedAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public Guid SecurityStampAtCreation { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool TryConsume(Guid userId, Guid securityStamp, AccountActionPurpose purpose, DateTime now)
    {
        if (UserId != userId || SecurityStampAtCreation != securityStamp || Purpose != purpose ||
            now < CreatedAtUtc || now >= ExpiresAtUtc || ConsumedAtUtc.HasValue || RevokedAtUtc.HasValue)
            return false;

        ConsumedAtUtc = now;
        return true;
    }

    public void Revoke(DateTime now)
    {
        if (!ConsumedAtUtc.HasValue) RevokedAtUtc ??= now;
    }
}
