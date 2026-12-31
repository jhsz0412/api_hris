using BuildingBlocks.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Scheduling.Application;
using Scheduling.Domain;

namespace Scheduling.Infrastructure;

internal sealed partial class SchedulingStore(SchedulingDbContext db) : ISchedulingStore
{
    public async Task<T> WriteAsync<T>(Guid companyId, Func<Task<T>> work, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
        {
            var gate = CompanyScheduleWriteLock.InMemoryGate(companyId);
            await gate.WaitAsync(ct);
            try { return await SaveAsync(); }
            finally { db.ChangeTracker.Clear(); gate.Release(); }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var resource = CompanyScheduleWriteLock.Resource(companyId);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @result < 0 THROW 51003, 'Scheduling operation lock unavailable.', 1;
                """, ct);
            var result = await SaveAsync();
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception error) when (error.GetBaseException() is SqlException { Number: 1205 or 51003 })
        {
            throw new InvalidOperationException("A concurrent scheduling operation interrupted this change. Reload and try again.", error);
        }
        finally { db.ChangeTracker.Clear(); }

        async Task<T> SaveAsync()
        {
            var result = await work();
            await db.SaveChangesAsync(ct);
            return result;
        }
    }

    public Task<ShiftDefinition[]> ShiftsAsync(Guid companyId, CancellationToken ct) => db.Shifts.AsNoTracking()
        .Where(shift => shift.CompanyId == companyId && shift.IsCurrent).Include(shift => shift.Breaks)
        .Include(shift => shift.Segments).Include(shift => shift.NightDifferentialWindows)
        .OrderBy(shift => shift.Code).ToArrayAsync(ct);

    public Task<ShiftDefinition?> CurrentShiftAsync(Guid companyId, Guid shiftId, bool track, CancellationToken ct) =>
        (track ? db.Shifts.AsTracking() : db.Shifts.AsNoTracking()).Include(shift => shift.Breaks)
            .Include(shift => shift.Segments).Include(shift => shift.NightDifferentialWindows)
            .SingleOrDefaultAsync(shift => shift.CompanyId == companyId && shift.ShiftId == shiftId && shift.IsCurrent, ct);

    public void Add(ShiftDefinition shift) => db.Shifts.Add(shift);
}
