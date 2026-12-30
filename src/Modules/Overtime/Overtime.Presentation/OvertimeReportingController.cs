using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Overtime.Application;
using Overtime.Domain;

namespace Overtime.Presentation;

[ApiController, Route("api/overtime")]
public sealed class OvertimeReportingController(OvertimeReportingService service) : ControllerBase
{
    [HttpGet("overview"), Authorize(Policy = "permission:" + OvertimePermissions.OverviewRead)]
    public Task<OvertimeOverview> Overview(DateOnly? from, DateOnly? to, Guid? employee, Guid? department, OvertimeWorkClass? classification,
        CancellationToken ct) => service.OverviewAsync(from, to, employee, department, classification, ct);

    [HttpGet("employees/{employee:guid}/history"), Authorize(Policy = "permission:" + OvertimePermissions.HistoryRead)]
    public Task<OvertimeEmployeeHistory> History(Guid employee, CancellationToken ct) => service.EmployeeHistoryAsync(employee, ct);
}
