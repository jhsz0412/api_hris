namespace Identity.Domain.Entities;

public sealed class Role
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; init; }
    public Guid Version { get; private set; } = Guid.NewGuid();
    public List<Permission> Permissions { get; } = [];

    public void ReplacePermissions(IEnumerable<Permission> permissions)
    {
        Permissions.Clear();
        Permissions.AddRange(permissions);
        Version = Guid.NewGuid();
    }
}
