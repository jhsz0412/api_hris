using Navigation.Application.DTOs;
using Navigation.Domain.Entities;

namespace Navigation.Application.Interfaces;

public interface INavigationRepository
{
    Task<List<MenuSection>> SectionsAsync(CancellationToken ct);
    Task<List<MenuSection>> SectionsForUpdateAsync(CancellationToken ct);
    Task<List<MenuItem>> ItemsAsync(CancellationToken ct);
    Task<List<MenuItem>> ItemsForUpdateAsync(CancellationToken ct);
    void AddSection(MenuSection section);
    void RemoveSection(MenuSection section);
    void AddItem(MenuItem item);
    void RemoveItem(MenuItem item);
    void AddAudit(NavigationAuditLog entry);
    Task<(NavigationAuditLog[] Items, int Total)> AuditAsync(NavigationAuditQuery query, CancellationToken ct);
    Task<T> WriteAsync<T>(Func<Task<T>> change, CancellationToken ct);
}
