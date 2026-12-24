namespace Identity.Domain.Entities;

public enum MfaPurpose { SignIn, RequiredEnrollment, SessionEnrollment }

public sealed class AuthenticationChallenge
{
    public const int AttemptLimit = 5;
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid UserId { get; init; }
    public required Guid SecurityStamp { get; init; }
    public required MfaPurpose Purpose { get; init; }
    public required string PrimaryMethod { get; init; }
    public required string ChallengeTokenHash { get; init; }
    public DateTime CreatedAtUtc { get; private set; }
    public required DateTime ExpiresAtUtc { get; init; }
    public int AttemptCount { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? PendingProtectedSecret { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool CanUse(User user, MfaPurpose purpose, DateTime now) =>
        Purpose == purpose && UserId == user.Id && SecurityStamp == user.SecurityStamp && user.CanLogin(now) &&
        now < ExpiresAtUtc && AttemptCount < AttemptLimit && CompletedAtUtc is null && RevokedAtUtc is null;

    public void StartEnrollment(string protectedSecret)
    {
        if (Purpose == MfaPurpose.SignIn || PendingProtectedSecret is not null)
            throw new InvalidOperationException("Enrollment cannot be started.");
        PendingProtectedSecret = protectedSecret;
    }

    public void Fail(DateTime now)
    {
        if (++AttemptCount >= AttemptLimit)
        {
            RevokedAtUtc = now;
            PendingProtectedSecret = null;
        }
    }

    public void Complete(DateTime now)
    {
        CompletedAtUtc = now;
        PendingProtectedSecret = null;
    }
}
