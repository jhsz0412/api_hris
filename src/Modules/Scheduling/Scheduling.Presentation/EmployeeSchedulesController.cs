using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduling.Application;

namespace Scheduling.Presentation;

[ApiController, Route("api/scheduling/schedules")]
public sealed class EmployeeSchedulesController(EmployeeScheduleService service) : ControllerBase
{
    [HttpGet("mine"), Authorize(Policy = "permission:" + SchedulingPermissions.MyScheduleRead)]
    public Task<ScheduleDayView[]> Mine([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        service.MineAsync(from, to, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesRead)]
    public Task<ScheduleAdminOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("assignments/{employeeId:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesRead)]
    public Task<AssignmentDetails[]> Assignments(Guid employeeId, CancellationToken ct) => service.AssignmentsAsync(employeeId, ct);

    [HttpGet("assignment-targets"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesRead)]
    public Task<EmployeeScheduleChoice[]> PreviewTargets([FromQuery] Guid[] employeeIds, [FromQuery] Guid? departmentId,
        [FromQuery] string? search, CancellationToken ct) => service.PreviewTargetsAsync(new(employeeIds, departmentId, search), ct);

    [HttpPost("assignments/preview"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesRead)]
    public Task<ScheduleAssignmentPreview> PreviewAssignment(ScheduleAssignmentInput input, CancellationToken ct) =>
        service.PreviewAssignmentAsync(input, ct);

    [HttpPost("assignments"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesManage)]
    public Task<AssignmentDetails[]> Assign(ScheduleAssignmentInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("assignments/{assignmentId:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesManage)]
    public Task<AssignmentDetails[]> EditAssignment(Guid assignmentId, ScheduleAssignmentInput input, CancellationToken ct) =>
        service.SaveAsync(assignmentId, input, ct);

    [HttpGet("publication-preview"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesRead)]
    public Task<SchedulePublication> Preview([FromQuery] Guid[] employeeIds, [FromQuery] DateOnly from,
        [FromQuery] DateOnly to, [FromQuery] bool replaceConflicts = false, CancellationToken ct = default) =>
        service.PublishAsync(new(employeeIds, from, to, replaceConflicts), true, ct);

    [HttpPost("publish"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesManage)]
    public Task<SchedulePublication> Publish(SchedulePublishInput input, CancellationToken ct) => service.PublishAsync(input, false, ct);

    [HttpGet("publication-history/{employeeId:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.SchedulesRead)]
    public Task<ScheduleDayView[]> History(Guid employeeId, [FromQuery] DateOnly workDate, CancellationToken ct) =>
        service.PublicationHistoryAsync(employeeId, workDate, ct);
}
