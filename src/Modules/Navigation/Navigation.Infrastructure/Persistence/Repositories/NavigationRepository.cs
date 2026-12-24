using System.Data;
using Microsoft.EntityFrameworkCore;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;
using Navigation.Domain.Entities;

namespace Navigation.Infrastructure.Persistence.Repositories;

public sealed class NavigationRepository(NavigationDbContext db) : INavigationRepository
{
    public Task<List<MenuSection>> SectionsAsync(CancellationToken ct) =>
        db.MenuSections.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Label).ToListAsync(ct);

    public Task<List<MenuSection>> SectionsForUpdateAsync(CancellationToken ct) =>
        db.MenuSections.ToListAsync(ct);

    public Task<List<MenuItem>> ItemsAsync(CancellationToken ct) =>
        db.MenuItems.AsNoTracking().Include(i => i.Permissions).OrderBy(i => i.SortOrder).ThenBy(i => i.Label)
            .ToListAsync(ct);

    public Task<List<MenuItem>> ItemsForUpdateAsync(CancellationToken ct) =>
        db.MenuItems.Include(i => i.Permissions).ToListAsync(ct);

    public void AddSection(MenuSection section) => db.MenuSections.Add(section);
    public void RemoveSection(MenuSection section) => db.MenuSections.Remove(section);
    public void AddItem(MenuItem item) => db.MenuItems.Add(item);
    public void RemoveItem(MenuItem item) => db.MenuItems.Remove(item);
    public void AddAudit(NavigationAuditLog entry) => db.NavigationAuditLogs.Add(entry);

    public async Task<(NavigationAuditLog[] Items, int Total)> AuditAsync(NavigationAuditQuery query, CancellationToken ct)
    {
        var audit = db.NavigationAuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.EntityType))
        {
            var entityType = query.EntityType.Trim();
            audit = audit.Where(a => a.EntityType == entityType);
        }
        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            audit = audit.Where(a => a.Action == action);
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            audit = audit.Where(a => a.EntityType.Contains(search) || a.Action.Contains(search) ||
                (a.OldValues != null && a.OldValues.Contains(search)) ||
                (a.NewValues != null && a.NewValues.Contains(search)) ||
                (a.EntityId.ToString().Contains(search)) ||
                (a.CorrelationId != null && a.CorrelationId.Contains(search)));
        }
        var total = await audit.CountAsync(ct);
        var items = await audit.OrderByDescending(a => a.PerformedAtUtc).ThenByDescending(a => a.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArrayAsync(ct);
        return (items, total);
    }

    public async Task<T> WriteAsync<T>(Func<Task<T>> change, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var result = await change();
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }
}
