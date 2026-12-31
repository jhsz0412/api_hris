using System.Data;
using System.Text.Json;
using BuildingBlocks.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Interfaces;
using Timekeeping.Application;
using Timekeeping.Domain;
using Timekeeping.Infrastructure.Persistence;

namespace Timekeeping.Infrastructure.Repositories;

internal sealed class AttendanceApplicationStore(TimekeepingDbContext db, ICompanyContext companies)
    : IAttendanceApplicationStore, IAttendanceAuthorizationReader
{
    public async Task<T> WriteAsync<T>(Guid company, Func<Task<T>> action, CancellationToken ct)
    {
        if (!db.Database.IsRelational())
        {
            var gate = CompanyScheduleWriteLock.InMemoryGate(company);
            await gate.WaitAsync(ct);
            try { return await SaveAsync(); }
            finally { db.ChangeTracker.Clear(); gate.Release(); }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var resource = CompanyScheduleWriteLock.Resource(company);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @result < 0 THROW 51006, 'Attendance application lock unavailable.', 1;
                """, ct);
            var result = await SaveAsync();
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException error)
        {
            throw new InvalidOperationException("The attendance application changed. Reload and retry.", error);
        }
        finally { db.ChangeTracker.Clear(); }

        async Task<T> SaveAsync()
        {
            var result = await action();
            await db.SaveChangesAsync(ct);
            return result;
        }
    }

    public Task<AttendanceApplication?> FindAsync(Guid company, Guid id, bool track, CancellationToken ct) =>
        (track ? db.AttendanceApplications : db.AttendanceApplications.AsNoTracking())
            .SingleOrDefaultAsync(app => app.CompanyId == company && app.Id == id, ct);

    public Task<AttendanceApplication[]> ListAsync(Guid company, Guid[] employees, AttendanceApplicationFilter filter, CancellationToken ct) =>
        Filter(company, employees, filter).OrderByDescending(app => app.ApplicationDate).ThenByDescending(app => app.Id)
            .Skip(filter.Offset).Take(50).ToArrayAsync(ct);

    private IQueryable<AttendanceApplication> Filter(Guid company, Guid[] employees, AttendanceApplicationFilter filter) =>
        db.AttendanceApplications.AsNoTracking().Where(app => app.CompanyId == company && employees.Contains(app.EmployeeId) &&
                (filter.Type == null || app.Type == filter.Type) && (filter.Status == null || app.Status == filter.Status) &&
                (filter.EmployeeId == null || app.EmployeeId == filter.EmployeeId) &&
                (filter.DepartmentId == null || app.DepartmentId == filter.DepartmentId) &&
                (filter.From == null || app.To >= filter.From) && (filter.To == null || app.From <= filter.To));

    public async Task<AttendanceOverview> OverviewAsync(Guid company, Guid[] employees, AttendanceApplicationFilter filter, CancellationToken ct)
    {
        var query = Filter(company, employees, filter);
        var pending = await query.CountAsync(app => app.Status == AttendanceApplicationStatus.Submitted ||
            app.Status == AttendanceApplicationStatus.UnderApproval, ct);
        var approved = query.Where(app => app.Status == AttendanceApplicationStatus.Approved)
            .Select(app => new { app.From, app.SubmittedSnapshotJson });
        var counts = new Dictionary<DateOnly, int>();
        var total = 0;
        await foreach (var row in approved.AsAsyncEnumerable().WithCancellation(ct))
        {
            total++;
            using var snapshot = JsonDocument.Parse(row.SubmittedSnapshotJson ?? "{}");
            if (snapshot.RootElement.TryGetProperty("days", out var days))
            {
                foreach (var day in days.EnumerateArray())
                    Add(day.GetProperty("schedule").GetProperty("workDate").Deserialize<DateOnly>());
            }
            else Add(row.From);
        }
        return new(pending, total, counts.OrderBy(item => item.Key).Select(item => new AttendanceCalendarDay(item.Key, item.Value)).ToArray());

        void Add(DateOnly date)
        {
            if (date >= filter.From && date <= filter.To)
                counts[date] = counts.GetValueOrDefault(date) + 1;
        }
    }

    public Task<int> OutstandingAsync(Guid company, Guid employee, CancellationToken ct)
    {
        RequireCompany(company);
        return db.AttendanceApplications.AsNoTracking().CountAsync(app => app.CompanyId == company &&
            app.EmployeeId == employee && (app.Status == AttendanceApplicationStatus.Submitted ||
                app.Status == AttendanceApplicationStatus.UnderApproval || app.Status == AttendanceApplicationStatus.Returned), ct);
    }

    public Task<AttendanceAuthorization[]> ApprovedAsync(Guid company, Guid employee, DateOnly rangeFrom, DateOnly rangeTo, CancellationToken ct)
    {
        RequireCompany(company);
        new ExpectedWorkQuery { FromDate = rangeFrom, ToDate = rangeTo }.Validate();
        return (from authorization in db.AttendanceAuthorizations.AsNoTracking()
                join application in db.AttendanceApplications.AsNoTracking()
                    on new { authorization.CompanyId, Id = authorization.ApplicationId } equals new { application.CompanyId, application.Id }
                where authorization.CompanyId == company && authorization.EmployeeId == employee &&
                    authorization.From <= rangeTo && authorization.To >= rangeFrom && application.Status == AttendanceApplicationStatus.Approved
                orderby authorization.From, authorization.ApprovedAtUtc, authorization.ApplicationId
                select authorization).ToArrayAsync(ct);
    }

    public async Task<bool> HasWorkConflictAsync(Guid company, Guid employee, DateOnly date, ExpectedWorkInterval? interval,
        bool overtimeFiling, CancellationToken ct)
    {
        RequireCompany(company);
        var from = DateOnly.FromDayNumber(Math.Max(DateOnly.MinValue.DayNumber, date.DayNumber - 1));
        var to = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, date.DayNumber + 1));
        var rows = await db.AttendanceApplications.AsNoTracking()
            .Where(app => app.CompanyId == company && app.EmployeeId == employee && app.From <= to && from <= app.To &&
                (app.Type == AttendanceApplicationType.OfficialBusiness || app.Type == AttendanceApplicationType.RemoteWork ||
                    app.Type == AttendanceApplicationType.RestDayWork) &&
                (app.Status == AttendanceApplicationStatus.Submitted || app.Status == AttendanceApplicationStatus.UnderApproval ||
                    app.Status == AttendanceApplicationStatus.Approved) && app.SubmittedSnapshotJson != null)
            .Select(app => new { app.Type, app.Status, app.From, app.To, app.SubmittedSnapshotJson }).ToArrayAsync(ct);
        foreach (var row in rows)
        {
            using var snapshot = JsonDocument.Parse(row.SubmittedSnapshotJson!);
            var root = snapshot.RootElement;
            if (interval is null)
            {
                if (root.TryGetProperty("days", out var days)
                    ? days.EnumerateArray().Any(day => day.GetProperty("schedule").GetProperty("workDate").Deserialize<DateOnly>() == date)
                    : row.From <= date && date <= row.To)
                    return true;
                continue;
            }
            var windows = ReadWindows(root);
            if (overtimeFiling && row.Type == AttendanceApplicationType.RestDayWork && row.Status == AttendanceApplicationStatus.Approved &&
                root.TryGetProperty("requiresOvertime", out var required) && required.GetBoolean() &&
                windows.Any(window => window.Start <= interval.Start && interval.End <= window.End))
                continue;
            if (windows.Any(window => window.Start < interval.End && interval.Start < window.End)) return true;
        }
        return false;
    }

    private void RequireCompany(Guid company)
    {
        if (companies.CompanyId != company || !companies.CanReadCompany(company))
            throw new UnauthorizedAccessException();
    }

    public async Task<bool> HasConflictAsync(AttendanceApplication application, ExpectedWorkInterval[] windows, CancellationToken ct)
    {
        var from = DateOnly.FromDayNumber(Math.Max(0, application.From.DayNumber - 1));
        var to = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, application.To.DayNumber + 1));
        var active = await db.AttendanceApplications.AsNoTracking().Where(app => app.CompanyId == application.CompanyId &&
            app.EmployeeId == application.EmployeeId && app.Id != application.Id && app.From <= to && from <= app.To &&
            (app.Status == AttendanceApplicationStatus.Submitted || app.Status == AttendanceApplicationStatus.UnderApproval ||
                app.Status == AttendanceApplicationStatus.Approved)).ToArrayAsync(ct);
        return active.Any(other => Conflicts(other));

        bool Conflicts(AttendanceApplication other)
        {
            var sameDates = other.From <= application.To && application.From <= other.To;
            if (sameDates && (other.Type == application.Type && !Placement(other.Type) ||
                other.Type == AttendanceApplicationType.Dtr || application.Type == AttendanceApplicationType.Dtr))
                return true;
            if (windows.Length == 0 || other.SubmittedSnapshotJson is null) return false;
            using var snapshot = JsonDocument.Parse(other.SubmittedSnapshotJson);
            return ReadWindows(snapshot.RootElement).Any(prior => windows.Any(item => prior.Start < item.End && item.Start < prior.End));
        }

        static bool Placement(AttendanceApplicationType type) => type is AttendanceApplicationType.OfficialBusiness or
            AttendanceApplicationType.RemoteWork or AttendanceApplicationType.RestDayWork;
    }

    private static ExpectedWorkInterval[] ReadWindows(JsonElement root)
    {
        var windows = root.TryGetProperty("windows", out var group) ? group.EnumerateArray().ToArray() :
            root.TryGetProperty("window", out var single) ? [single] : [];
        return windows.Select(item => new ExpectedWorkInterval(item.GetProperty("start").GetDateTimeOffset(),
            item.GetProperty("end").GetDateTimeOffset())).ToArray();
    }

    public Task<AttendanceApplicationEvent[]> HistoryAsync(Guid company, Guid id, CancellationToken ct) =>
        db.AttendanceApplicationEvents.AsNoTracking().Where(row => row.CompanyId == company && row.ApplicationId == id)
            .OrderBy(row => row.Version).ToArrayAsync(ct);

    public Task<AttendanceApprovalReceipt?> ReceiptAsync(Guid company, Guid eventId, CancellationToken ct) =>
        db.AttendanceApprovalReceipts.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == company && row.EventId == eventId, ct);

    public async Task<(Guid Company, Guid Application)[]> DueAsync(DateTime utc, CancellationToken ct)
    {
        var rows = await db.AttendanceApplications.AsNoTracking()
            .Where(app => app.Status == AttendanceApplicationStatus.Submitted && app.RetryAtUtc <= utc)
            .OrderBy(app => app.RetryAtUtc).Select(app => new { app.CompanyId, app.Id }).Take(50).ToArrayAsync(ct);
        return rows.Select(row => (row.CompanyId, row.Id)).ToArray();
    }

    public void Add(AttendanceApplication application) => db.AttendanceApplications.Add(application);
    public void Add(AttendanceApplicationEvent entry) => db.AttendanceApplicationEvents.Add(entry);
    public void Add(AttendanceApprovalReceipt receipt) => db.AttendanceApprovalReceipts.Add(receipt);
    public void Add(AttendanceAuthorization authorization) => db.AttendanceAuthorizations.Add(authorization);
}
