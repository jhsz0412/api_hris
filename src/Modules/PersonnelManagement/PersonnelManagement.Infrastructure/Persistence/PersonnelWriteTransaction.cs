using System.Collections.Concurrent;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace PersonnelManagement.Infrastructure.Persistence;

internal sealed class PersonnelWriteTransaction(PersonnelManagementDbContext db)
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> LocalLocks = new();

    private static string Resource(Guid companyId, string resource) => $"Personnel.{resource}:{companyId:D}";

    internal async Task<T> RunAsync<T>(Guid companyId, string resource, Func<Task<T>> command, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        var lockResource = Resource(companyId, resource);
        if (!db.Database.IsRelational())
        {
            // The in-memory provider has no transactions or SQL application locks. Serialize the
            // same company/resource writes in-process so tests exercise the same invariants.
            var gate = LocalLocks.GetOrAdd(lockResource, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(ct);
            try
            {
                var localResult = await command();
                await db.SaveChangesAsync(ct);
                return localResult;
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
                IF @result < 0 THROW 51002, 'Personnel operation lock unavailable.', 1;
                """, ct);
            var result = await command();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 or 51002 })
        {
            throw new InvalidOperationException("A concurrent personnel operation interrupted this change. Reload and try again.", error);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
