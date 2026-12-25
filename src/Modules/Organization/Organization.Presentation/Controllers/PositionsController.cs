using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/positions")]
public sealed class PositionsController(PositionService positions) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:positions.read")]
    public Task<List<PositionResponse>> List(CancellationToken ct) => positions.ListAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:positions.read")]
    public Task<PositionResponse> Get(Guid id, CancellationToken ct) => positions.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:positions.manage")]
    public Task<PositionResponse> Create(PositionRequest request, CancellationToken ct) =>
        positions.SaveAsync(null, request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:positions.manage")]
    public Task<PositionResponse> Update(Guid id, PositionRequest request, CancellationToken ct) =>
        positions.SaveAsync(id, request, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:positions.manage")]
    public Task<PositionResponse> Status(Guid id, PositionStatusRequest request, CancellationToken ct) =>
        positions.SetStatusAsync(id, request, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:positions.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await positions.DeleteAsync(id, ct);
        return NoContent();
    }
}
