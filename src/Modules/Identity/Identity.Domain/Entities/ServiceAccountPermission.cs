namespace Identity.Domain.Entities;

public sealed class ServiceAccountPermission
{
    public required Guid ServiceAccountId { get; init; }
    public required Guid PermissionId { get; init; }
    public List<ServiceAccountPermissionScope> Scopes { get; } = [];
}
