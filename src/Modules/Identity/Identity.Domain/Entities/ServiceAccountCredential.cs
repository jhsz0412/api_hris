namespace Identity.Domain.Entities;

public sealed class ServiceAccountCredential
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ServiceAccountId { get; init; }
    public required string SecretHash { get; init; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public DateTime? LastUsedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    private ServiceAccountCredential() { }

    public ServiceAccountCredential(DateTime expiresAtUtc) => ExpiresAtUtc = expiresAtUtc;

    public bool IsValid(DateTime now) => RevokedAtUtc is null && ExpiresAtUtc > now;
    public void Revoke(DateTime now) => RevokedAtUtc ??= now;
    public void MarkUsed(DateTime now) => LastUsedAtUtc = now;

    public void Retire(DateTime now, int overlapMinutes)
    {
        if (overlapMinutes == 0) Revoke(now);
        else if (ExpiresAtUtc > now.AddMinutes(overlapMinutes))
            ExpiresAtUtc = now.AddMinutes(overlapMinutes);
    }
}
