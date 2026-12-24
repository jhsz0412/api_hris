using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IAccountActionStore
{
    Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct);
    (AccountActionToken Token, string Secret) Issue(User user, AccountActionPurpose purpose, DateTime now);
    Task<AccountActionToken?> FindAsync(string secret, CancellationToken ct);
    Task RevokeOthersAsync(AccountActionToken consumed, DateTime now, CancellationToken ct);
    Task<bool> TryCommitAsync(CancellationToken ct);
}

public interface IAccountActionEmail
{
    bool DeliveryEnabled { get; }
    Task SendAsync(string recipient, AccountActionPurpose purpose, string secret, CancellationToken ct);
}

public interface IPasswordRecoveryQueue
{
    bool TryEnqueue(string email);
}
