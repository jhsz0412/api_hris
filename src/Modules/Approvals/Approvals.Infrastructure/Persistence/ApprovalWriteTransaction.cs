using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Approvals.Infrastructure.Persistence;

internal sealed class ApprovalWriteTransaction(ApprovalsDbContext db)
{
    internal static string WorkflowResource(Guid companyId) => $"Approvals.WorkflowManagement:{companyId:D}";

    internal async Task<T> RunAsync<T>(IsolationLevel isolation, (string Resource, string Mode)[] locks,
        Func<Task<T>> command, CancellationToken ct)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(isolation, ct)
            : null;
        try
        {
            if (transaction is not null)
            {
                foreach (var (resource, mode) in locks)
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        DECLARE @result int;
                        EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = {mode},
                            @LockOwner = 'Transaction', @LockTimeout = 10000;
                        IF @result < 0 THROW 51001, 'Approval operation lock unavailable.', 1;
                        """, ct);
            }

            var result = await command();
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 or 51001 })
        {
            throw new InvalidOperationException("A concurrent approval operation interrupted this change. Reload and try again.", error);
        }
        finally
        {
            // A retry in the same scope must read the database, including after a rolled back save.
            db.ChangeTracker.Clear();
        }
    }
}
