using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Leave.Infrastructure.Persistence;

internal sealed class LeaveWriteTransaction(LeaveDbContext db)
{
    internal static string Resource(string resource, Guid companyId) => $"Leave.{resource}:{companyId:D}";

    internal async Task<T> RunAsync<T>(Guid companyId, string resource, Func<Task<T>> command, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        try
        {
            if (transaction is not null)
            {
                var lockResource = Resource(resource, companyId);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DECLARE @result int;
                    EXEC @result = sys.sp_getapplock @Resource = {lockResource}, @LockMode = 'Exclusive',
                        @LockOwner = 'Transaction', @LockTimeout = 10000;
                    IF @result < 0 THROW 51002, 'Leave operation lock unavailable.', 1;
                    """, ct);
            }

            var result = await command();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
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
