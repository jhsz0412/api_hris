namespace Identity.Domain.Entities;

public sealed class UserMfaMethod
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid UserId { get; init; }
    public string MethodType { get; private set; } = "totp";
    public string? ProtectedSecret { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? ConfirmedAtUtc { get; private set; }
    public DateTime? LastUsedAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public long? LastUsedTimeStep { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool IsEnabled => ConfirmedAtUtc.HasValue && RevokedAtUtc is null;

    public void Confirm(string protectedSecret, long matchedStep, DateTime now)
    {
        ProtectedSecret = protectedSecret;
        ConfirmedAtUtc = LastUsedAtUtc = now;
        RevokedAtUtc = null;
        LastUsedTimeStep = matchedStep;
    }

    public bool TryUse(long matchedStep, DateTime now)
    {
        if (!IsEnabled || matchedStep <= LastUsedTimeStep) return false;
        LastUsedTimeStep = matchedStep;
        LastUsedAtUtc = now;
        return true;
    }

    public void Revoke(DateTime now)
    {
        RevokedAtUtc = now;
        ProtectedSecret = null;
    }
}
