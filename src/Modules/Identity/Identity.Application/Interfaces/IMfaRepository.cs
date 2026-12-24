using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IMfaRepository
{
    Task<AuthenticationChallenge?> ChallengeAsync(string tokenHash, CancellationToken ct);
    Task<UserMfaMethod?> MethodAsync(Guid userId, CancellationToken ct);
    Task<List<MfaRecoveryCode>> UnusedCodesAsync(Guid userId, CancellationToken ct);
    Task<bool> SaveOutcomeAsync(string action, Guid? userId, bool success, CancellationToken ct);
}
