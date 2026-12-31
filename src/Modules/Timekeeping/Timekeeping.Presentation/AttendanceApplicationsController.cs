using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timekeeping.Application;

namespace Timekeeping.Presentation;

[ApiController, Authorize, Route("api/timekeeping/applications")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AttendanceApplicationsController(AttendanceApplicationService applications) : ControllerBase
{
    [HttpGet("options")]
    public Task<AttendanceApplicationOptions> Options([FromQuery] bool mine, CancellationToken ct) =>
        applications.OptionsAsync(mine, ct);

    [HttpGet]
    public Task<AttendanceApplicationRow[]> List([FromQuery] bool mine, [FromQuery] AttendanceApplicationFilter filter, CancellationToken ct) =>
        applications.ListAsync(mine, filter, ct);

    [HttpGet("overview")]
    public Task<AttendanceOverview> Overview([FromQuery] AttendanceApplicationFilter filter, CancellationToken ct) =>
        applications.OverviewAsync(filter, ct);

    [HttpGet("employees/{employee:guid}")]
    public Task<EmployeeAttendanceHistory> Employee(Guid employee, CancellationToken ct) =>
        applications.EmployeeHistoryAsync(employee, ct);

    [HttpGet("{id:guid}")]
    public Task<AttendanceApplicationView> Details(Guid id, [FromQuery] bool mine, CancellationToken ct) =>
        applications.DetailsAsync(id, mine, ct);

    [HttpGet("evidence"), Authorize(Policy = "permission:" + AttendanceApplicationPermissions.Manage)]
    public Task<AttendanceEvidence[]> Evidence([FromQuery] Guid? employeeId, CancellationToken ct) =>
        applications.EvidenceAsync(employeeId, ct);

    [HttpGet("work-context"), Authorize(Policy = "permission:" + AttendanceApplicationPermissions.Manage)]
    public Task<AttendanceWorkContext> Context([FromQuery] Guid? employeeId, [FromQuery] DateOnly workDate, CancellationToken ct) =>
        applications.WorkContextAsync(employeeId, workDate, ct);

    [HttpPost("preview"), Authorize(Policy = "permission:" + AttendanceApplicationPermissions.Manage)]
    public Task<object> Preview(AttendanceApplicationInput input, CancellationToken ct) => applications.PreviewAsync(input, ct);

    [HttpPost, Authorize(Policy = "permission:" + AttendanceApplicationPermissions.Manage)]
    public Task<AttendanceApplicationView> Create(AttendanceApplicationInput input, CancellationToken ct) =>
        applications.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + AttendanceApplicationPermissions.Manage)]
    public Task<AttendanceApplicationView> Update(Guid id, AttendanceApplicationInput input, CancellationToken ct) =>
        applications.SaveAsync(id, input, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + AttendanceApplicationPermissions.Manage)]
    public Task<AttendanceApplicationView> Submit(Guid id, AttendanceApplicationAction input, CancellationToken ct) =>
        applications.SubmitAsync(id, input.Version, ct);

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, AttendanceApplicationAction input, CancellationToken ct)
    {
        await applications.CancelAsync(id, input, ct);
        return NoContent();
    }
}
