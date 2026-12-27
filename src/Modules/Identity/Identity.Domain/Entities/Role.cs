namespace Identity.Domain.Entities;

public sealed class Role
{
    public Guid CompanyId { get; init; } = CompanySecurity.DefaultCompanyId;
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set { field = value.Trim(); NormalizedName = field.ToUpperInvariant(); } }
    public string NormalizedName { get; private set; } = "";
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsSystemRole { get; set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void RotateVersion() => Version = Guid.NewGuid();
    public Guid Version { get; private set; } = Guid.NewGuid();
    public List<Permission> Permissions { get; } = [];

    public void ReplacePermissions(IEnumerable<Permission> permissions)
    {
        Permissions.Clear();
        Permissions.AddRange(permissions);
        Version = Guid.NewGuid();
    }
}
