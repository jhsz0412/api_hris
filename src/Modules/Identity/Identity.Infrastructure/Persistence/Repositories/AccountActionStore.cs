using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Persistence.Repositories;

internal sealed class AccountActionStore(IdentityDbContext db, IIdentityRepository repository,
    IOptions<RecoveryOptions> options) : IAccountActionStore
{
    private DbSet<AccountActionToken> Tokens => db.Set<AccountActionToken>();

    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct) =>
        db.Users.Include(u => u.Credential).SingleOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);

    public (AccountActionToken Token, string Secret) Issue(User user, AccountActionPurpose purpose, DateTime now)
    {
        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var minutes = purpose switch
        {
            AccountActionPurpose.ResetPassword => options.Value.PasswordResetMinutes,
            AccountActionPurpose.VerifyEmail => options.Value.VerificationMinutes,
            AccountActionPurpose.AcceptInvitation => options.Value.InvitationMinutes,
            _ => throw new ArgumentOutOfRangeException(nameof(purpose))
        };
        var token = new AccountActionToken(user.Id, user.SecurityStamp, purpose, Hash(secret), now,
            TimeSpan.FromMinutes(minutes));
        Tokens.Add(token);
        return (token, secret);
    }

    public Task<AccountActionToken?> FindAsync(string secret, CancellationToken ct)
    {
        if (secret is not { Length: 43 }) return Task.FromResult<AccountActionToken?>(null);
        var hash = Hash(secret);
        return Tokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
    }

    private static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    public async Task RevokeOthersAsync(AccountActionToken consumed, DateTime now, CancellationToken ct)
    {
        var outstanding = Tokens.Where(t => t.UserId == consumed.UserId && t.Id != consumed.Id &&
            t.ConsumedAtUtc == null && t.RevokedAtUtc == null && t.ExpiresAtUtc > now);
        if (consumed.Purpose == AccountActionPurpose.VerifyEmail)
            outstanding = outstanding.Where(t => t.Purpose == AccountActionPurpose.VerifyEmail);

        foreach (var token in await outstanding.ToListAsync(ct)) token.Revoke(now);
    }

    public async Task<bool> TryCommitAsync(CancellationToken ct)
    {
        try
        {
            // One SaveChanges transaction covers consumption, credential, sessions and audit.
            await repository.SaveAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
