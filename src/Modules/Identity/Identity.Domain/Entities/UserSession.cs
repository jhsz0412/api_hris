namespace Identity.Domain.Entities;

public sealed class UserSession
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserId { get; init; }
    public DateTime AuthenticatedAtUtc { get; init; }
    public DateTime LastActivityAtUtc { get; set; }
    public DateTime AbsoluteExpiresAtUtc { get; init; }
    public required string AuthenticationMethod { get; init; }
    public DateTime? MfaSatisfiedAtUtc { get; init; }
    public Guid SecurityStampAtCreation { get; init; }
    public required string AccessVersion { get; init; }
    public string? DeviceLabel { get; init; }
    public string? UserAgent { get; set; }
    public string? CreatedIpAddress { get; set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public Guid? RevokedByUserId { get; private set; }
    public string? RevocationReason { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool Valid(User user, Guid? employeeStamp, DateTime now) =>
        user.Id == UserId && user.CanLogin(now) && RevokedAtUtc is null && AbsoluteExpiresAtUtc > now &&
        user.SecurityStamp == SecurityStampAtCreation && user.AccessVersion(employeeStamp) == AccessVersion;

    public void Revoke(Guid? actor, string reason)
    {
        if (RevokedAtUtc.HasValue) return;
        RevokedAtUtc = DateTime.UtcNow;
        RevokedByUserId = actor;
        RevocationReason = reason;
    }
}

public sealed class RefreshToken
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserSessionId { get; init; }
    public required string TokenHash { get; init; }
    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; init; }
    public DateTime? ConsumedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public Guid? ReplacedByTokenId { get; set; }
    public byte[] RowVersion { get; private set; } = [];
}
