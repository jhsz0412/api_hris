using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class IdentityRepository(IdentityDbContext db) : IIdentityRepository
{
    private IQueryable<User> Accounts => db.Users.Include(u => u.Roles).ThenInclude(r => r.Permissions);

    public Task<User?> FindAsync(string username, CancellationToken ct) =>
        Accounts.SingleOrDefaultAsync(u => u.NormalizedUsername == username, ct);

    public Task<User?> FindAsync(Guid id, CancellationToken ct) =>
        Accounts.SingleOrDefaultAsync(u => u.Id == id, ct);

    public Task<List<User>> UsersAsync(CancellationToken ct) =>
        db.Users.Include(u => u.Roles).OrderBy(u => u.Username).ToListAsync(ct);

    public Task<List<Role>> RolesAsync(CancellationToken ct) =>
        db.Roles.Include(r => r.Permissions).OrderBy(r => r.Name).ToListAsync(ct);

    public Task<List<Permission>> PermissionsAsync(CancellationToken ct) =>
        db.Permissions.OrderBy(p => p.Code).ToListAsync(ct);

    public Task<bool> IsRevokedAsync(Guid id, CancellationToken ct) =>
        db.RevokedTokens.AnyAsync(t => t.Id == id, ct);

    public void Audit(string action, Guid? userId) => db.AuditLogs.Add(new()
    {
        ActorUserId = db.Actor, Entity = "Authentication", Action = action, RecordKey = userId?.ToString() ?? "Unknown"
    });

    public void Add<T>(T entity) where T : class => db.Add(entity);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
