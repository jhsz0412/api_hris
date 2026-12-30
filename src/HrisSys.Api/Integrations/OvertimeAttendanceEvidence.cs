using Overtime.Application;
using Overtime.Domain;
using Timekeeping.Application;

namespace HrisSys.Api.Integrations;

internal sealed class OvertimeAttendanceEvidence(RawAttendanceService attendance) : IOvertimeAttendanceEvidence
{
    public async Task<OvertimePunch[]> ReadAsync(Guid employee, DateOnly from, DateOnly to, CancellationToken ct)
    {
        try
        {
            var rows = await attendance.ListAsync(new RawAttendanceQuery
            {
                EmployeeId = employee, FromDate = from, ToDate = to, PageSize = RawAttendanceQuery.MaximumPageSize
            }, ct);
            return rows.Items.Where(x => x.EmployeeId == employee && !x.IsSimulated)
                .Select(x => new OvertimePunch(new OvertimePunchReference(x.SourceSystem, x.SourceInstance, x.SourceTransactionId),
                    new DateTimeOffset(DateTime.SpecifyKind(x.PunchTimeUtc, DateTimeKind.Utc)), x.PunchState)).ToArray();
        }
        catch (UnauthorizedAccessException) { return []; }
    }
}
