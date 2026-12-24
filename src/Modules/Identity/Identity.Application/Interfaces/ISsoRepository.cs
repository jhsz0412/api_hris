using Identity.Application.DTOs;
using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface ISsoRepository
{
    Task<bool> IsEnabledAsync(string providerKey, CancellationToken ct);
    Task<ExternalIdentityProvider?> ProviderAsync(string providerKey, bool register, CancellationToken ct);
    Task<UserExternalLogin?> LoginAsync(Guid providerId, string issuer, string subject, CancellationToken ct);
    Task<bool> LinkAsync(UserExternalLogin login, Guid actorId, bool provisioning, CancellationToken ct);
}

public interface ISsoBrowser
{
    Task<string?> BeginAsync(string providerKey, SsoSession? linkSession);
    Task<SsoProof?> TakeAsync();
}
