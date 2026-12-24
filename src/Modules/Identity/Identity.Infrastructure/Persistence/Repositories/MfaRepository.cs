using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class MfaRepository(IdentityDbContext db, IIdentityRepository identity) : IMfaRepository
{
    public Task<AuthenticationChallenge?> ChallengeAsync(string tokenHash, CancellationToken ct) =>
        db.Set<AuthenticationChallenge>().SingleOrDefaultAsync(x => x.ChallengeTokenHash == tokenHash, ct);

    public Task<UserMfaMethod?> MethodAsync(Guid userId, CancellationToken ct) =>
        db.Set<UserMfaMethod>().SingleOrDefaultAsync(x => x.UserId == userId && x.MethodType == "totp", ct);

    public Task<List<MfaRecoveryCode>> UnusedCodesAsync(Guid userId, CancellationToken ct) =>
        db.Set<MfaRecoveryCode>().Where(x => x.UserId == userId && x.UsedAtUtc == null && x.RevokedAtUtc == null)
            .ToListAsync(ct);

    public async Task<bool> SaveOutcomeAsync(string action, Guid? userId, bool success, CancellationToken ct)
    {
        identity.Audit(success ? action : action + "Failed", userId);
        try
        {
            // The challenge, factor, user stamp and outcome must commit together.
            await identity.SaveAsync(ct);
            return success;
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException ||
            error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // A competing request won. Discard its stale counterpart, including any success audit.
            db.ChangeTracker.Clear();
            identity.Audit(action + "Failed", userId);
            await identity.SaveAsync(ct);
            return false;
        }
    }
}
