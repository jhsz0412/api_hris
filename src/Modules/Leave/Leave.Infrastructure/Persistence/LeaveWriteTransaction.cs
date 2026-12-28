using System.Collections.Concurrent;
using System.Data;
using BuildingBlocks.Infrastructure;
using Leave.Application;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveWriteTransaction(LeaveDbContext db)
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> LocalLocks = new();

    internal static string Resource(string resource, Guid companyId) => $"Leave.{resource}:{companyId:D}";

    internal async Task<T> RunAsync<T>(Guid companyId, string resource, Func<Task<T>> command, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
        {
            // The in-memory provider has no transactions or SQL application locks. Serialize the
            // same company/resource writes in-process so tests exercise the same invariants.
            var gate = resource == LeaveWriteResources.Balances ? CompanyScheduleWriteLock.InMemoryGate(companyId)
                : LocalLocks.GetOrAdd(Resource(resource, companyId), _ => new SemaphoreSlim(1, 1));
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
            var lockResource = resource == LeaveWriteResources.Balances ? CompanyScheduleWriteLock.Resource(companyId) : Resource(resource, companyId);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {lockResource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @result < 0 THROW 51002, 'Leave operation lock unavailable.', 1;
                """, ct);

            var result = await command();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 or 51002 })
        {
            throw new InvalidOperationException("A concurrent leave operation interrupted this change. Reload and try again.", error);
        }
        finally
        {
            // A retry in the same scope must read the database, including after a rolled back save.
            db.ChangeTracker.Clear();
        }
    }
}
