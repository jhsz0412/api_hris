using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduling.Application;
using Scheduling.Domain;

namespace Scheduling.Presentation;

[ApiController, Route("api/scheduling/changes")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ScheduleChangesController(ScheduleChangeService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + SchedulingPermissions.ChangesRead)]
    public Task<ScheduleChangeView[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + SchedulingPermissions.ChangesRead)]
    public Task<ScheduleChangeOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("current"), Authorize(Policy = "permission:" + SchedulingPermissions.ChangesManage)]
    public Task<ScheduleDayView[]> Current([FromQuery] Guid? employeeId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        service.CurrentAsync(employeeId, from, to, false, ct);

    [HttpGet("evidence"), Authorize(Policy = "permission:" + SchedulingPermissions.ChangesManage)]
    public Task<ScheduleChangeEvidence[]> Evidence([FromQuery] Guid? employeeId, CancellationToken ct) =>
        service.EvidenceAsync(employeeId, false, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.ChangesRead)]
    public Task<ScheduleChangeDetail> Details(Guid id, CancellationToken ct) => service.DetailsAsync(id, ct);

    [HttpPost("preview"), Authorize(Policy = "permission:" + SchedulingPermissions.ChangesManage)]
    public Task<ScheduleChangePreview> Preview(ScheduleChangeInput input, CancellationToken ct) => service.PreviewAsync(input, false, ct);

    [HttpPost, Authorize(Policy = "permission:" + SchedulingPermissions.ChangesManage)]
    public Task<ScheduleChangeView> Create(ScheduleChangeInput input, CancellationToken ct) => service.SaveAsync(null, input, false, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.ChangesManage)]
    public Task<ScheduleChangeView> Update(Guid id, ScheduleChangeInput input, CancellationToken ct) => service.SaveAsync(id, input, false, ct);

    [HttpPost("{id:guid}/submit"), Authorize(Policy = "permission:" + SchedulingPermissions.ChangesManage)]
    public Task<ScheduleChangeView> Submit(Guid id, ScheduleChangeVersion input, CancellationToken ct) => service.SubmitAsync(id, input, ct);

    [HttpPost("{id:guid}/cancel"), Authorize(Policy = "permission:" + SchedulingPermissions.ChangesCancel)]
    public Task<ScheduleChangeView> Cancel(Guid id, CancellationToken ct) => service.CancelAsync(id, ct);

    [HttpPost("override/preview"), Authorize(Policy = "permission:" + SchedulingPermissions.OverridesManage)]
    public Task<ScheduleChangePreview> PreviewOverride(ScheduleChangeInput input, CancellationToken ct) => service.PreviewAsync(input, true, ct);

    [HttpPost("override"), Authorize(Policy = "permission:" + SchedulingPermissions.OverridesManage)]
    public Task<ScheduleChangeView> ApplyOverride(ScheduleChangeInput input, CancellationToken ct) => service.SaveAsync(null, input, true, ct);

    [HttpPost("{id:guid}/dismiss-conflict"), Authorize(Policy = "permission:" + SchedulingPermissions.OverridesManage)]
    public Task<ScheduleChangeView> Dismiss(Guid id, ScheduleChangeResolution input, CancellationToken ct) => service.DismissAsync(id, input, ct);
}
