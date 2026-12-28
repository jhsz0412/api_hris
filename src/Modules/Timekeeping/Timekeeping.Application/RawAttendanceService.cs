using Organization.Application.Interfaces;

namespace Timekeeping.Application;

public sealed class RawAttendanceService(
    ITimekeepingAccess access,
    IEmployeeReadScopeResolver scopes,
    ITimekeepingOrganizationDirectory organization,
    IRawAttendanceRepository repository)
{
    public async Task<RawAttendancePageResponse> ListAsync(RawAttendanceQuery query, CancellationToken ct)
    {
        query.Validate();
        var actor = access.RequireAttendanceRead();
        var scope = scopes.Resolve(TimekeepingPermissions.AttendanceRead);
        Guid[]? visibleEmployeeIds = null;
        if (!scope.HasGlobalAccess)
        {
            visibleEmployeeIds = await organization.VisibleEmployeeIdsAsync(actor.CompanyId, scope, ct);
            if (query.EmployeeId is Guid requested && !visibleEmployeeIds.Contains(requested))
                return new RawAttendancePageResponse([], 0, query.Page, query.PageSize);
        }

        var result = await repository.ReadAsync(new RawAttendanceReadRequest(
            actor.CompanyId, query.EmployeeId, visibleEmployeeIds, query.FromDate, query.ToDate,
            query.Page, query.PageSize), ct);
        var employeeIds = result.Items.Where(row => row.Transaction.EmployeeId.HasValue)
            .Select(row => row.Transaction.EmployeeId!.Value).Distinct().ToArray();
        var employees = await organization.EmployeesByIdsAsync(actor.CompanyId, employeeIds, ct);
        var items = result.Items.Select(row =>
        {
            employees.TryGetValue(row.Transaction.EmployeeId ?? Guid.Empty, out var employee);
            return ToResponse(row.Transaction, employee?.EmployeeNumber ?? row.EmployeeNumber,
                employee?.Name ?? row.EmployeeName);
        }).ToArray();
        return new RawAttendancePageResponse(items, result.Total, query.Page, query.PageSize);
    }

    public async Task<RawAttendanceOptionsResponse> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireAttendanceRead();
        var scope = scopes.Resolve(TimekeepingPermissions.AttendanceRead);
        var timeZoneId = await organization.TimeZoneAsync(actor.CompanyId, ct);
        var employees = await organization.VisibleEmployeesAsync(actor.CompanyId, scope, ct);
        return new RawAttendanceOptionsResponse(
            employees.Select(employee => new RawAttendanceEmployeeOption(employee.Id, employee.EmployeeNumber,
                employee.Name, employee.BiometricsId)).ToArray(),
            timeZoneId);
    }

    private static RawAttendanceLogResponse ToResponse(Timekeeping.Domain.RawAttendanceTransaction transaction,
        string? employeeNumber, string? employeeName) =>
        new(transaction.CompanyId, transaction.SourceSystem, transaction.SourceInstance,
            transaction.SourceTransactionId, transaction.SourceRecordId, transaction.EmployeeId,
            employeeNumber, employeeName, transaction.EmpCode, transaction.PunchTime, transaction.PunchTimeUtc,
            transaction.SourceTimeZoneId, transaction.PunchState, transaction.VerifyType, transaction.WorkCode,
            transaction.TerminalSn, transaction.TerminalAlias, transaction.AreaAlias, transaction.UploadTime,
            transaction.ImportedAtUtc,
            string.Equals(transaction.SourceSystem, "Simulation", StringComparison.OrdinalIgnoreCase));
}
