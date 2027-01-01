using Organization.Application.Interfaces;
using Timekeeping.Domain;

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
        Guid[]? visible = null;
        var search = query.Search?.Trim();
        if (query.DepartmentId.HasValue || !string.IsNullOrEmpty(search))
        {
            visible = (await organization.VisibleEmployeesAsync(actor.CompanyId, scope, ct))
                .Where(employee => (!query.DepartmentId.HasValue || employee.DepartmentId == query.DepartmentId) &&
                    (string.IsNullOrEmpty(search) || Matches(employee, search)))
                .Select(employee => employee.Id).ToArray();
        }
        else if (!scope.HasGlobalAccess)
            visible = await organization.VisibleEmployeeIdsAsync(actor.CompanyId, scope, ct);

        var result = await repository.ReadAsync(actor.CompanyId, visible, query, ct);
        var employeeIds = result.Items.Select(row => row.EmployeeId).OfType<Guid>().Distinct().ToArray();
        var employees = await organization.EmployeesByIdsAsync(actor.CompanyId, employeeIds, ct);
        var company = await organization.CompanyAsync(actor.CompanyId, ct);
        var items = result.Items.Select(row =>
        {
            employees.TryGetValue(row.EmployeeId ?? Guid.Empty, out var employee);
            return ToResponse(row, company.Name, employee);
        }).ToArray();
        return new RawAttendancePageResponse(items, result.Total, query.Page, query.PageSize, result.Summary);
    }

    public async Task<RawAttendanceOptionsResponse> OptionsAsync(CancellationToken ct)
    {
        var actor = access.RequireAttendanceRead();
        var scope = scopes.Resolve(TimekeepingPermissions.AttendanceRead);
        var company = await organization.CompanyAsync(actor.CompanyId, ct);
        var employees = await organization.VisibleEmployeesAsync(actor.CompanyId, scope, ct);
        var departments = employees.Where(employee => employee.DepartmentId.HasValue && employee.DepartmentName != null)
            .Select(employee => new RawAttendanceDepartment(employee.DepartmentId!.Value, employee.DepartmentName!))
            .Distinct().OrderBy(department => department.Name).ToArray();
        var devices = await repository.DevicesAsync(actor.CompanyId,
            scope.HasGlobalAccess ? null : employees.Select(employee => employee.Id).ToArray(), ct);
        return new RawAttendanceOptionsResponse(
            employees.Select(employee => new RawAttendanceEmployeeOption(employee.Id, employee.EmployeeNumber,
                employee.Name, employee.BiometricsId, employee.DepartmentId)).ToArray(),
            company.TimeZoneId, company.Name, departments, devices);
    }

    private static bool Matches(TimekeepingOrganizationEmployee employee, string search) =>
        employee.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        employee.EmployeeNumber.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        employee.BiometricsId?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;

    private static RawAttendanceLogResponse ToResponse(RawAttendanceTransaction transaction, string companyName,
        TimekeepingOrganizationEmployee? employee) =>
        new(transaction.CompanyId, transaction.SourceSystem, transaction.SourceInstance,
            transaction.SourceTransactionId, transaction.SourceRecordId, transaction.EmployeeId,
            employee?.EmployeeNumber, employee?.Name, transaction.EmpCode, transaction.PunchTime, transaction.PunchTimeUtc,
            transaction.SourceTimeZoneId, transaction.PunchState, transaction.VerifyType, transaction.WorkCode,
            transaction.TerminalSn, transaction.TerminalAlias, transaction.AreaAlias, transaction.UploadTime,
            transaction.ImportedAtUtc,
            string.Equals(transaction.SourceSystem, "Simulation", StringComparison.OrdinalIgnoreCase),
            companyName, employee?.DepartmentName);
}
