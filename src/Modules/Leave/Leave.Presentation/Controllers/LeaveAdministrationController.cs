using Leave.Application;
using Leave.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leave.Presentation.Controllers;

[ApiController, Route("api/leave/administration")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LeaveAdministrationController(LeaveAdministrationService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + LeavePermissions.AdministrationRead)]
    public Task<LeaveAdminRow[]> List([FromQuery] Guid? employeeId, [FromQuery] Guid? leaveTypeId, [FromQuery] LeaveApplicationStatus? status,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] int offset, CancellationToken ct) =>
        service.ListAsync(new(employeeId, leaveTypeId, status, from, to, offset), ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + LeavePermissions.AdministrationRead)]
    public Task<LeaveAdminOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("overview"), Authorize(Policy = "permission:" + LeavePermissions.AdministrationRead)]
    public Task<LeaveOverview> Overview([FromQuery] Guid? departmentId, CancellationToken ct) =>
        service.OverviewAsync(departmentId, ct);

    [HttpGet("calendar"), Authorize(Policy = "permission:" + LeavePermissions.AdministrationRead)]
    public Task<LeaveCalendarRow[]> Calendar([FromQuery] Guid? departmentId, [FromQuery] DateOnly from, [FromQuery] DateOnly to,
        CancellationToken ct) => service.CalendarAsync(departmentId, from, to, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.AdministrationRead)]
    public Task<LeaveAdminDetails> Details(Guid id, CancellationToken ct) => service.DetailsAsync(id, ct);

    [HttpPost("{id:guid}/cancel-approved"), Authorize(Policy = "permission:" + LeavePermissions.AdministrationCancel)]
    public async Task<IActionResult> CancelApproved(Guid id, ApprovedLeaveCancellationInput input, CancellationToken ct)
    {
        await service.CancelApprovedAsync(id, input, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/attachments/{fileId:guid}"), Authorize(Policy = "permission:" + LeavePermissions.AdministrationRead)]
    [Authorize(Policy = "permission:" + LeavePermissions.AdministrationSensitive)]
    public async Task<FileContentResult> Download(Guid id, Guid fileId, CancellationToken ct)
    {
        var file = await service.DownloadAsync(id, fileId, ct);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Bytes, file.ContentType, file.FileName);
    }
}
