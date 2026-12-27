using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduling.Application;
using Scheduling.Domain;

namespace Scheduling.Presentation;

[ApiController, Route("api/scheduling/shifts")]
public sealed class ShiftsController(ShiftService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + SchedulingPermissions.ShiftsRead)]
    public Task<ShiftDetails[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.ShiftsRead)]
    public Task<ShiftDetails> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("{id:guid}/preview"), Authorize(Policy = "permission:" + SchedulingPermissions.ShiftsRead)]
    public Task<ResolvedShift> Preview(Guid id, [FromQuery] DateOnly workDate, CancellationToken ct) =>
        service.ResolveAsync(id, workDate, ct);

    [HttpPost, Authorize(Policy = "permission:" + SchedulingPermissions.ShiftsManage)]
    public Task<ShiftDetails> Create(ShiftInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.ShiftsManage)]
    public Task<ShiftDetails> Update(Guid id, ShiftInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);
}
