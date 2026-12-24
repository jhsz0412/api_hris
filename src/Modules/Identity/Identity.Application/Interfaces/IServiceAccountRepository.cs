using Identity.Application.DTOs;
using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IServiceAccountRepository
{
    Task<PageResult<ServiceAccount>> ListAsync(PageQuery page, CancellationToken ct);
    Task<ServiceAccount?> FindAsync(Guid id, CancellationToken ct);
    Task<bool> IsActiveUserAsync(Guid id, CancellationToken ct);
    Task<ServiceCredentialResponse[]> CredentialHistoryAsync(Guid id, CancellationToken ct);
    Task<List<ServiceAccountCredential>> ActiveCredentialsAsync(Guid id, DateTime now, CancellationToken ct);
    Task<ServiceAccountCredential?> CredentialAsync(Guid accountId, Guid credentialId, CancellationToken ct);
    Task<(ServiceAccount Account, ServiceAccountCredential Credential)?> FindClientAsync(
        string clientId, Guid credentialId, CancellationToken ct);
    Task<IReadOnlyList<Grant>?> CurrentGrantsAsync(Guid accountId, Guid credentialId, DateTime now, CancellationToken ct);
    Task<Permission?> FindPermissionAsync(Guid id, CancellationToken ct);
    Task<List<ServiceAccountPermission>> PermissionsAsync(Guid id, CancellationToken ct);
    void Add<T>(T entity) where T : class;
    void Remove(ServiceAccountPermission permission);
    Task SaveAsync(string action, Guid? actor, CancellationToken ct);
    Task RecordFailureAsync(string action, Guid? actor, CancellationToken ct);
}
