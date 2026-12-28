using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Recruitment.Infrastructure.Persistence;

internal sealed class RecruitmentWriteTransaction(RecruitmentDbContext db)
{
    public async Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var result = await action();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 })
        {
            throw new InvalidOperationException("Recruitment records changed concurrently. Reload and try again.", error);
        }
        finally { db.ChangeTracker.Clear(); }
    }
}
