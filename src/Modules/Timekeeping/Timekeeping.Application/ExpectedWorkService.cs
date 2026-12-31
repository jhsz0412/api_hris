using Organization.Application.Interfaces;

namespace Timekeeping.Application;

public sealed class ExpectedWorkService(
    ITimekeepingAccess access,
    IEmployeeReadScopeResolver scopes,
    ITimekeepingOrganizationDirectory organization,
    IExpectedWorkSource source)
{
    public async Task<ExpectedWorkResponse> ListAsync(ExpectedWorkQuery query, CancellationToken ct)
    {
        query.Validate();
        var actor = access.RequireAttendanceRead();
        var scope = scopes.Resolve(TimekeepingPermissions.AttendanceRead);
        var timeZoneId = await organization.TimeZoneAsync(actor.CompanyId, ct);
        Guid[] employeeIds;
        if (query.EmployeeId is Guid requested)
        {
            if (requested == Guid.Empty) throw new ArgumentException("Select a valid company employment.");
            if (scope.HasGlobalAccess)
            {
                var employees = await organization.EmployeesByIdsAsync(actor.CompanyId, [requested], ct);
                if (!employees.ContainsKey(requested))
                    return new ExpectedWorkResponse(actor.CompanyId, timeZoneId, []);
            }
            else
            {
                var visibleIds = await organization.VisibleEmployeeIdsAsync(actor.CompanyId, scope, ct);
                if (!visibleIds.Contains(requested))
                    return new ExpectedWorkResponse(actor.CompanyId, timeZoneId, []);
            }
            employeeIds = [requested];
        }
        else
        {
            employeeIds = (await organization.VisibleEmployeesAsync(actor.CompanyId, scope, ct))
                .Select(employee => employee.Id).ToArray();
        }

        var days = new List<ExpectedWorkDay>();
        foreach (var employeeId in employeeIds)
            days.AddRange(await source.ReadAsync(actor.CompanyId, employeeId, query.FromDate, query.ToDate, ct));
        return new ExpectedWorkResponse(actor.CompanyId, timeZoneId, days.ToArray());
    }
}
