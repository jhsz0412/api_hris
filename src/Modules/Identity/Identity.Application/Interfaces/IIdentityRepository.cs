using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IIdentityRepository
{
    Task<User?> FindAsync(string username, CancellationToken ct);
    Task<User?> FindAsync(Guid id, CancellationToken ct);
    Task<List<User>> UsersAsync(CancellationToken ct);
    Task<List<Role>> RolesAsync(CancellationToken ct);
    Task<List<Permission>> PermissionsAsync(CancellationToken ct);
    Task<bool> IsRevokedAsync(Guid id, CancellationToken ct);
    void Audit(string action, Guid? userId);
    void Add<T>(T entity) where T : class;
    Task SaveAsync(CancellationToken ct);
}
