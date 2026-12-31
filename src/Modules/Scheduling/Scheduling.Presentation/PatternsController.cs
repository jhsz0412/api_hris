using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduling.Application;

namespace Scheduling.Presentation;

[ApiController, Route("api/scheduling/patterns")]
public sealed class PatternsController(PatternService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:" + SchedulingPermissions.PatternsRead)]
    public Task<PatternDetails[]> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("shifts"), Authorize(Policy = "permission:" + SchedulingPermissions.PatternsRead)]
    public Task<ShiftDetails[]> Options(CancellationToken ct) => service.OptionsAsync(ct);

    [HttpGet("work-locations"), Authorize(Policy = "permission:" + SchedulingPermissions.PatternsRead)]
    public Task<PatternLocation[]> Locations(CancellationToken ct) => service.LocationsAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.PatternsRead)]
    public Task<PatternDetails> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("{id:guid}/preview"), Authorize(Policy = "permission:" + SchedulingPermissions.PatternsRead)]
    public Task<PatternPreviewDay[]> Preview(Guid id, [FromQuery] DateOnly anchor, [FromQuery] DateOnly from,
        [FromQuery] DateOnly to, CancellationToken ct) => service.PreviewAsync(id, anchor, from, to, ct);

    [HttpPost, Authorize(Policy = "permission:" + SchedulingPermissions.PatternsManage)]
    public Task<PatternDetails> Create(PatternInput input, CancellationToken ct) => service.SaveAsync(null, input, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:" + SchedulingPermissions.PatternsManage)]
    public Task<PatternDetails> Update(Guid id, PatternInput input, CancellationToken ct) => service.SaveAsync(id, input, ct);
}
