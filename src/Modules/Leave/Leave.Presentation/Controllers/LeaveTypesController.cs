using Leave.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leave.Presentation.Controllers;

[ApiController, Route("api/leave/types")]
public sealed class LeaveTypesController(LeavePolicyService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + LeavePermissions.PoliciesRead)]
    public Task<LeaveTypeResponse[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.PoliciesRead)]
    public Task<LeaveTypeResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("options"), Authorize(Policy = "permission:" + LeavePermissions.PoliciesRead)]
    public Task<LeavePolicyOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpPost, Authorize(Policy = "permission:" + LeavePermissions.PoliciesManage)]
    public Task<LeaveTypeResponse> Create(LeaveTypeInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + LeavePermissions.PoliciesManage)]
    public Task<LeaveTypeResponse> Update(Guid id, LeaveTypeInput input, CancellationToken ct) =>
        service.SaveAsync(id, input, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:" + LeavePermissions.PoliciesManage)]
    public Task<LeaveTypeResponse> Status(Guid id, LeaveTypeStatusInput input, CancellationToken ct) =>
        service.SetStatusAsync(id, input, ct);

    [HttpPost("{id:guid}/preview"), Authorize(Policy = "permission:" + LeavePermissions.PoliciesRead)]
    public Task<LeavePreviewResult> Preview(Guid id, LeavePreviewInput input, CancellationToken ct) =>
        service.PreviewAsync(id, input, ct);
}
