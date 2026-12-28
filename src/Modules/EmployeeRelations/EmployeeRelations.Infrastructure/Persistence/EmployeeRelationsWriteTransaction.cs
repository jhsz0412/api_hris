using System.Collections.Concurrent;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EmployeeRelations.Infrastructure.Persistence;

internal sealed class EmployeeRelationsWriteTransaction(EmployeeRelationsDbContext db)
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> LocalLocks = new();

    internal async Task<T> RunAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct)
    {
        var lockResource = $"EmployeeRelations.{resource}:{companyId:D}";
        if (!db.Database.IsRelational())
        {
            var gate = LocalLocks.GetOrAdd(lockResource, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(ct);
            try
            {
                var result = await change();
                await db.SaveChangesAsync(ct);
                return result;
            }
            finally
            {
                db.ChangeTracker.Clear();
                gate.Release();
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {lockResource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @result < 0 THROW 51002, 'Employee Relations operation lock unavailable.', 1;
                """, ct);
            var result = await change();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 or 51002 })
        {
            throw new InvalidOperationException("A concurrent Employee Relations operation interrupted this change. Reload and try again.", error);
        }
        finally { db.ChangeTracker.Clear(); }
    }
}
