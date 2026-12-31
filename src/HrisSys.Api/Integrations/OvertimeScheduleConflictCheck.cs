using Microsoft.EntityFrameworkCore;
using Overtime.Domain;
using Overtime.Infrastructure;
using Scheduling.Application;

namespace HrisSys.Api.Integrations;

internal sealed class OvertimeScheduleConflictCheck(OvertimeDbContext db) : IScheduleOvertimeCheck
{
    public async Task<ScheduleOvertimeConflict[]> OpenAsync(Guid companyId, Guid[] employees, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rows = await db.Requests.AsNoTracking()
            .Where(row => row.CompanyId == companyId && employees.Contains(row.EmployeeId) &&
                row.WorkDate >= from && row.WorkDate <= to &&
                (row.State == OvertimeRequestState.Submitted || row.State == OvertimeRequestState.UnderApproval ||
                    row.State == OvertimeRequestState.Approved))
            .OrderBy(row => row.WorkDate).ThenBy(row => row.Id)
            .Select(row => new
            {
                row.Id, row.EmployeeId, row.WorkDate, row.StartsAt, row.EndsAt, row.State, row.Reason
            }).ToArrayAsync(ct);
        return rows.Select(row => new ScheduleOvertimeConflict(row.Id, row.EmployeeId, row.WorkDate, row.StartsAt,
            row.EndsAt, row.State.ToString(), row.Reason)).ToArray();
    }
}
