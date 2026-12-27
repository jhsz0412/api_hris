using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class ServiceAccountRepository(IdentityDbContext db, IIdentityRepository identity, CurrentAccess? current = null) : IServiceAccountRepository
{
    private DbSet<ServiceAccount> Accounts => db.Set<ServiceAccount>();
    private DbSet<ServiceAccountCredential> Credentials => db.Set<ServiceAccountCredential>();

    public async Task<PageResult<ServiceAccount>> ListAsync(PageQuery page, CancellationToken ct)
    {
        var query = Accounts.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(page.Search))
            query = query.Where(a => a.Name.Contains(page.Search) || a.ClientId.Contains(page.Search));
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(a => a.Name).ThenBy(a => a.Id)
            .Skip(page.Offset).Take(page.PageSize).ToArrayAsync(ct);
        return new(items, total);
    }

    public Task<ServiceAccount?> FindAsync(Guid id, CancellationToken ct) =>
        Accounts.SingleOrDefaultAsync(a => a.Id == id, ct);

    public Task<bool> IsActiveUserAsync(Guid id, CancellationToken ct) =>
        db.Users.AnyAsync(u => u.Id == id && u.IsActive, ct);

    public Task<ServiceCredentialResponse[]> CredentialHistoryAsync(Guid id, CancellationToken ct) =>
        Credentials.Where(c => c.ServiceAccountId == id).OrderByDescending(c => c.CreatedAtUtc)
            .Select(c => new ServiceCredentialResponse(c.Id, c.CreatedAtUtc, c.ExpiresAtUtc, c.RevokedAtUtc, c.LastUsedAtUtc))
            .ToArrayAsync(ct);

    public Task<List<ServiceAccountCredential>> ActiveCredentialsAsync(Guid id, DateTime now, CancellationToken ct) =>
        Credentials.Where(c => c.ServiceAccountId == id && c.RevokedAtUtc == null && c.ExpiresAtUtc > now)
            .ToListAsync(ct);

    public Task<ServiceAccountCredential?> CredentialAsync(Guid accountId, Guid credentialId, CancellationToken ct) =>
        Credentials.SingleOrDefaultAsync(c => c.Id == credentialId && c.ServiceAccountId == accountId, ct);

    public async Task<(ServiceAccount Account, ServiceAccountCredential Credential)?> FindClientAsync(
        string clientId, Guid credentialId, CancellationToken ct)
    {
        var result = await (from c in Credentials
                            join a in Accounts on c.ServiceAccountId equals a.Id
                            where c.Id == credentialId && a.ClientId == clientId
                            select new { Account = a, Credential = c }).SingleOrDefaultAsync(ct);
        return result is null ? null : (result.Account, result.Credential);
    }

    public async Task<IReadOnlyList<Grant>?> CurrentGrantsAsync(Guid accountId, Guid credentialId, DateTime now, CancellationToken ct)
    {
        // A missing credential is different from a valid principal with no current grants.
        var current = await (from c in Credentials.AsNoTracking()
                             join a in Accounts on c.ServiceAccountId equals a.Id
                             where c.Id == credentialId && a.Id == accountId && a.IsActive &&
                                   (a.ExpiresAtUtc == null || a.ExpiresAtUtc > now) &&
                                   c.RevokedAtUtc == null && c.ExpiresAtUtc > now
                             select new
                             {
                                 Grants = (from s in db.Set<ServiceAccountPermissionScope>()
                                           join p in db.Permissions on s.PermissionId equals p.Id
                                           where s.ServiceAccountId == a.Id && p.IsActive
                                           select new Grant(p.Code, s.ScopeType, s.DepartmentId) { CompanyId = s.CompanyId }).ToList()
                             }).SingleOrDefaultAsync(ct);
        return current?.Grants;
    }

    public Task<Permission?> FindPermissionAsync(Guid id, CancellationToken ct) =>
        db.Permissions.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);

    public Task<List<ServiceAccountPermission>> PermissionsAsync(Guid id, CancellationToken ct) =>
        db.Set<ServiceAccountPermission>().Include(p => p.Scopes).Where(p => p.ServiceAccountId == id).ToListAsync(ct);

    public void Add<T>(T entity) where T : class
    {
        db.Add(entity);
        if (entity is ServiceAccount account && current?.CompanyId is Guid company)
            db.CompanyMemberships.Add(new CompanyMembership { PrincipalId = account.Id, CompanyId = company, IsService = true });
    }
    public void Remove(ServiceAccountPermission permission) => db.Remove(permission);

    public async Task SaveAsync(string action, Guid? actor, CancellationToken ct)
    {
        identity.Audit(action, actor);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException ||
            error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await RecordFailureAsync(action, actor, ct);
            throw;
        }
    }

    public Task RecordFailureAsync(string action, Guid? actor, CancellationToken ct)
    {
        // Discard rejected mutations and any staged success audit before recording the failure.
        db.ChangeTracker.Clear();
        identity.Audit(action + "Failed", actor);
        return db.SaveChangesAsync(ct);
    }
}
