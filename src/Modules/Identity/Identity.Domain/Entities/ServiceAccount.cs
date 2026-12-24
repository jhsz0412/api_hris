namespace Identity.Domain.Entities;

public sealed class ServiceAccount
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string ClientId { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime? ExpiresAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    private ServiceAccount() { }

    public ServiceAccount(string name, string? description, Guid ownerUserId, DateTime? expiresAtUtc)
    {
        Configure(name, description, ownerUserId, expiresAtUtc);
    }

    public void Configure(string name, string? description, Guid ownerUserId, DateTime? expiresAtUtc)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || description?.Length > 500 || ownerUserId == Guid.Empty)
            throw new ArgumentException("Provide a name, owner and valid description.");
        if (expiresAtUtc.HasValue && (expiresAtUtc.Value.Kind != DateTimeKind.Utc || expiresAtUtc <= DateTime.UtcNow))
            throw new ArgumentException("Account expiry must be a future UTC timestamp.");
        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        OwnerUserId = ownerUserId;
        ExpiresAtUtc = expiresAtUtc;
    }

    public bool CanAuthenticate(DateTime now) => IsActive && (ExpiresAtUtc is null || ExpiresAtUtc > now);

    public void SetActive(bool active) => IsActive = active;

    // Serialize credential and grant changes with account edits using the account row version.
    public void Touch() => UpdatedAtUtc = DateTime.UtcNow;
}
