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
    public DateTime? PasswordChangedAtUtc { get; private set; }
    public bool MustChangePassword { get; private set; }
    public int AccessFailedCount { get; private set; }
    public bool LockoutEnabled { get; private set; } = true;
    public DateTime? LockoutEndAtUtc { get; private set; }
    public DateTime? DeactivatedAtUtc { get; private set; }
    public string? DeactivationReason { get; private set; }
    public DateTime? LastSuccessfulLoginAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public required string PasswordHash { get; set; }
    public bool IsActive { get; private set; } = true;
    public Guid SecurityStamp { get; private set; } = Guid.NewGuid();
    public List<Role> Roles { get; } = [];

    public bool CanLogin(DateTime now) => IsActive && !(LockoutEnabled && LockoutEndAtUtc > now);

    public void LoginFailed(DateTime now)
    {
        AccessFailedCount++;
        if (LockoutEnabled && AccessFailedCount >= 5)
        {
            LockoutEndAtUtc = now.AddMinutes(15);
            AccessFailedCount = 0;
            InvalidateSessions();
        }
    }

    public void LoginSucceeded(DateTime now)
    {
        LastSuccessfulLoginAtUtc = now;
        AccessFailedCount = 0;
        LockoutEndAtUtc = null;
    }

    public void Configure(Guid? employeeId, string? email, bool mustChangePassword)
    {
        EmployeeId = employeeId;
        var address = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (Email != address) EmailConfirmedAtUtc = null;
        Email = address;
        NormalizedEmail = Email?.ToUpperInvariant();
        MustChangePassword = mustChangePassword;
        InvalidateSessions();
    }

    public void ChangePassword(string hash)
    {
        PasswordHash = hash;
        PasswordChangedAtUtc = DateTime.UtcNow;
        MustChangePassword = false;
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

    public void ReplaceRoles(IEnumerable<Role> roles)
    {
        Roles.Clear();
        Roles.AddRange(roles);
        InvalidateSessions();
    }

    public void InvalidateSessions() => SecurityStamp = Guid.NewGuid();

    public string AccessVersion(Guid? employeeStamp = null)
    {
        var versions = string.Join(".", Roles.Select(r => r.Version).Order().Prepend(SecurityStamp));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(versions + employeeStamp)));
    }
}
