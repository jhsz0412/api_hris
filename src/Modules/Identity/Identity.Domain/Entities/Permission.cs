namespace Identity.Domain.Entities;

public sealed class Permission
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Module { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public byte[] RowVersion { get; private set; } = [];
    public required string Code { get; init; }
}
