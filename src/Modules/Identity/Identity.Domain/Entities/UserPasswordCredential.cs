namespace Identity.Domain.Entities;

public sealed class UserPasswordCredential
{
    public Guid UserId { get; init; }
    public string PasswordHash { get; private set; } = null!;
    public DateTime? PasswordChangedAtUtc { get; private set; }
    public bool MustChangePassword { get; internal set; }
    public int AccessFailedCount { get; private set; }
    public DateTime? LockoutEndAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    internal bool Failed(DateTime now)
    {
        if (++AccessFailedCount < 5) return false;
        LockoutEndAtUtc = now.AddMinutes(15);
        AccessFailedCount = 0;
        return true;
    }

    public void Unlock()
    {
        AccessFailedCount = 0;
        LockoutEndAtUtc = null;
    }

    internal void Change(string hash)
    {
        PasswordHash = hash;
        PasswordChangedAtUtc = DateTime.UtcNow;
        MustChangePassword = false;
        Unlock();
    }
}
