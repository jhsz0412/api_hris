namespace Identity.Domain.Entities;

public sealed class UserExternalLogin
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserId { get; private set; }
    public Guid ExternalIdentityProviderId { get; private set; }
    public string Issuer { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public DateTime LinkedAtUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? LastLoginAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    private UserExternalLogin() { }

    public UserExternalLogin(Guid userId, ExternalIdentityProvider provider, string issuer, string subject)
    {
        if (userId == Guid.Empty || !Accepts(provider, issuer, subject))
            throw new ArgumentException("Invalid external identity.");
        UserId = userId;
        ExternalIdentityProviderId = provider.Id;
        Issuer = issuer;
        Subject = subject;
    }

    // SQL Server pads strings for comparison, even with a binary collation.
    // Reject padded identifiers instead of trimming them into another account.
    public static bool Accepts(ExternalIdentityProvider provider, string issuer, string subject) =>
        provider.IsEnabled && issuer == provider.Authority &&
        !string.IsNullOrEmpty(subject) && subject.Length <= 255 && subject == subject.Trim() &&
        subject.All(c => c is >= ' ' and <= '~');

    public void RecordLogin() => LastLoginAtUtc = DateTime.UtcNow;
}
