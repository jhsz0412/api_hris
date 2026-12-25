using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class IdentityRepository(IdentityDbContext db) : IIdentityRepository
{
    private IQueryable<User> AccountGraph => db.Users.Include(u => u.Credential)
        .Include(u => u.Assignments).ThenInclude(a => a.Role).ThenInclude(r => r.Permissions)
        .Include(u => u.Assignments).ThenInclude(a => a.Scopes);

    private IQueryable<User> Accounts => AccountGraph.AsSingleQuery();

    public Task<User?> FindAsync(string username, CancellationToken ct) =>
        Accounts.SingleOrDefaultAsync(u => u.NormalizedUsername == username, ct);
    public Task<User?> FindAsync(Guid id, CancellationToken ct) => Accounts.SingleOrDefaultAsync(u => u.Id == id, ct);

    public async Task<PageResult<User>> UsersAsync(Guid[]? employeeIds, Guid? id, PageQuery page, CancellationToken ct)
    {
        var query = AccountGraph.AsSplitQuery().AsNoTrackingWithIdentityResolution();
        if (employeeIds is not null)
            query = query.Where(u => u.EmployeeId.HasValue && employeeIds.Contains(u.EmployeeId.Value));
        if (id.HasValue) query = query.Where(u => u.Id == id);
        if (!string.IsNullOrWhiteSpace(page.Search))
        {
            var search = page.Search.Trim().ToUpperInvariant();
            query = query.Where(u => u.NormalizedUsername.Contains(search));
        }
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(u => u.NormalizedUsername).ThenBy(u => u.Id).Skip(page.Offset)
            .Take(page.PageSize).ToArrayAsync(ct);
        return new(items, total);
    }

    public Task<List<Role>> RolesAsync(CancellationToken ct) =>
        db.Roles.Include(r => r.Permissions).OrderBy(r => r.Name).ToListAsync(ct);
    public Task<List<Permission>> PermissionsAsync(CancellationToken ct) =>
        db.Permissions.OrderBy(p => p.Code).ToListAsync(ct);
    public Task<Permission?> FindPermissionAsync(Guid id, CancellationToken ct) =>
        db.Permissions.SingleOrDefaultAsync(p => p.Id == id, ct);
    public Task<bool> PermissionCodeExistsAsync(string code, CancellationToken ct) =>
        db.Permissions.AnyAsync(p => p.Code == code, ct);
    public async Task<bool> PermissionAssignedAsync(Guid permissionId, Guid excludedRoleId, CancellationToken ct) =>
        await db.RolePermissions.AnyAsync(rp => rp.PermissionId == permissionId && rp.RoleId != excludedRoleId, ct)
        || await db.ServiceAccountPermissions.AnyAsync(sp => sp.PermissionId == permissionId, ct);

    public Task<bool> HasOtherActiveSystemAdministratorAsync(Guid excludeUserId, CancellationToken ct) =>
        db.Users.AnyAsync(u => u.Id != excludeUserId && u.IsActive && u.Assignments.Any(a =>
            a.Role.IsSystemRole && a.Role.IsActive && a.Scopes.Any(s => s.ScopeType == ScopeType.Organization)), ct);

    public Task<UserSession?> SessionAsync(Guid id, CancellationToken ct) =>
        db.UserSessions.SingleOrDefaultAsync(s => s.Id == id, ct);
    public Task<RefreshToken?> RefreshAsync(string digest, CancellationToken ct) =>
        db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == digest, ct);

    public async Task RevokeAsync(Guid sessionId, Guid? actor, string reason, CancellationToken ct)
    {
        // Conflicting refresh/revocation transactions must re-read the committed family.
        for (var attempt = 0; ; attempt++)
        {
            var session = await SessionAsync(sessionId, ct);
            if (session is null) return;
            session.Revoke(actor, reason);
            var tokens = await db.RefreshTokens.Where(t => t.UserSessionId == sessionId && t.RevokedAtUtc == null).ToListAsync(ct);
            foreach (var token in tokens) token.RevokedAtUtc = DateTime.UtcNow;
            try { await db.SaveChangesAsync(ct); return; }
            catch (DbUpdateConcurrencyException) when (attempt < 3)
            {
                db.ChangeTracker.Clear();
                db.Record(reason, session.UserId);
            }
        }
    }

    public async Task RevokeAllAsync(Guid userId, Guid? actor, string reason, CancellationToken ct)
    {
        var sessions = await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAtUtc == null).ToListAsync(ct);
        foreach (var session in sessions) session.Revoke(actor, reason);
        var ids = sessions.Select(s => s.Id).ToArray();
        if (ids.Length > 0)
            foreach (var token in await db.RefreshTokens.Where(t => ids.Contains(t.UserSessionId) && t.RevokedAtUtc == null).ToListAsync(ct))
                token.RevokedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<PageResult<SessionInfo>> SessionsAsync(Guid userId, PageQuery page, CancellationToken ct)
    {
        var query = db.UserSessions.AsNoTracking().Where(s => s.UserId == userId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(s => s.AuthenticatedAtUtc).ThenBy(s => s.Id).Skip(page.Offset)
            .Take(page.PageSize).Select(s => new SessionInfo(s.Id,s.AuthenticatedAtUtc,s.LastActivityAtUtc,
                s.AbsoluteExpiresAtUtc,s.AuthenticationMethod,s.MfaSatisfiedAtUtc,s.DeviceLabel,s.RevokedAtUtc)).ToArrayAsync(ct);
        return new(items,total);
    }

    public async Task<PageResult<AuditInfo>> AuditAsync(PageQuery page, CancellationToken ct)
    {
        var query = db.AuthenticationAuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(page.Search)) query = query.Where(e => e.EventType.Contains(page.Search));
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(e => e.OccurredAtUtc).ThenBy(e => e.Id).Skip(page.Offset)
            .Take(page.PageSize).Select(e => new AuditInfo(e.Id,e.OccurredAtUtc,e.EventType,e.Outcome,e.ActorUserId,
                e.ActorServiceAccountId,e.TargetUserId,e.SessionId,e.CorrelationId,e.ReasonCode,e.Metadata)).ToArrayAsync(ct);
        return new(items,total);
    }

    public async Task<bool> TryRotateAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return false; }
    }

    public async Task TouchAsync(UserSession session, CancellationToken ct)
    {
        // A best-effort activity write must not defeat an in-flight refresh's concurrency check.
        var now = DateTime.UtcNow;
        if (db.Database.IsRelational())
        {
            await db.UserSessions.Where(s => s.Id == session.Id && s.RevokedAtUtc == null &&
                s.LastActivityAtUtc < now.AddMinutes(-1)).ExecuteUpdateAsync(set =>
                    set.SetProperty(s => s.LastActivityAtUtc, now), ct);
            await db.Entry(session).ReloadAsync(ct);
        }
        else
        {
            session.LastActivityAtUtc = now;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<int> ScrubExpiredClientMetadataAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        if (db.Database.IsRelational())
        {
            return await db.UserSessions
                .Where(s => s.AuthenticatedAtUtc < cutoffUtc && (s.CreatedIpAddress != null || s.UserAgent != null))
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.CreatedIpAddress, (string?)null)
                    .SetProperty(s => s.UserAgent, (string?)null), ct);
        }

        var expired = await db.UserSessions
            .Where(s => s.AuthenticatedAtUtc < cutoffUtc && (s.CreatedIpAddress != null || s.UserAgent != null))
            .ToListAsync(ct);
        foreach (var session in expired)
        {
            session.CreatedIpAddress = null;
            session.UserAgent = null;
        }
        if (expired.Count > 0) await db.SaveChangesAsync(ct);
        return expired.Count;
    }

    public void Audit(string action, Guid? userId) => db.Record(action,userId);
    public void Add<T>(T entity) where T : class => db.Add(entity);
    public void Remove<T>(T entity) where T : class => db.Remove(entity);
    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
