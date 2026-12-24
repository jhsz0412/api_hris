namespace Identity.Domain.Entities;

public sealed class User
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? EmployeeId { get; private set; }
    public required string Username { get; init { field = value.Trim(); NormalizedUsername = field.ToUpperInvariant(); } }
    public string NormalizedUsername { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? NormalizedEmail { get; private set; }
    public DateTime? EmailConfirmedAtUtc { get; private set; }
    public DateTime? DeactivatedAtUtc { get; private set; }
    public string? DeactivationReason { get; private set; }
    public DateTime? LastSuccessfulLoginAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public bool IsActive { get; private set; } = true;
    public Guid SecurityStamp { get; private set; } = Guid.NewGuid();
    public UserPasswordCredential? Credential { get; private set; }
    public List<UserRole> Assignments { get; } = [];

    public bool CanLogin(DateTime now) => IsActive && !(Credential?.LockoutEndAtUtc > now);

    public void LoginFailed(DateTime now)
    {
        if (Credential?.Failed(now) == true) InvalidateSessions();
    }

    public void LoginSucceeded(DateTime now)
    {
        LastSuccessfulLoginAtUtc = now;
        Credential?.Unlock();
    }

    public void Configure(Guid? employeeId, string? email, bool mustChangePassword)
    {
        EmployeeId = employeeId;
        var address = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (Email != address) EmailConfirmedAtUtc = null;
        Email = address;
        NormalizedEmail = Email?.ToUpperInvariant();
        if (mustChangePassword && Credential is null) throw new ArgumentException("Password credential required.");
        if (Credential is not null) Credential.MustChangePassword = mustChangePassword;
        InvalidateSessions();
    }

    public void ConfirmEmail()
    {
        if (Email is null) throw new ArgumentException("No email address.");
        EmailConfirmedAtUtc = DateTime.UtcNow;
    }

    public void ChangePassword(string hash)
    {
        Credential ??= new UserPasswordCredential { UserId = Id };
        Credential.Change(hash);
        InvalidateSessions();
    }

    public void SetActive(bool active, string? reason = null)
    {
        if (active == IsActive) return;
        IsActive = active;
        DeactivatedAtUtc = active ? null : DateTime.UtcNow;
        DeactivationReason = active ? null : reason;
        InvalidateSessions();
    }

    public void InvalidateSessions() => SecurityStamp = Guid.NewGuid();

    public string AccessVersion(Guid? employeeStamp = null)
    {
        var versions = Assignments.Select(x => x.Role.Version).Order().Prepend(SecurityStamp);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(string.Join(".", versions) + employeeStamp)));
    }
}
