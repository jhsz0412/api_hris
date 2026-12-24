namespace Identity.Domain.Entities;

public sealed class MfaRecoveryCode
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid UserId { get; init; }
    public required string CodeHash { get; init; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UsedAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Use(DateTime now)
    {
        if (UsedAtUtc.HasValue || RevokedAtUtc.HasValue)
            throw new InvalidOperationException("Recovery code is no longer valid.");
        UsedAtUtc = now;
    }

    public void Revoke(DateTime now) => RevokedAtUtc = now;
}
