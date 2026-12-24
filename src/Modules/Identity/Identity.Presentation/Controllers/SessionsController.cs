using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/users"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SessionsController(IIdentityRepository repository, CurrentAccess caller) : ControllerBase
{
    [HttpGet("sessions")]
    public Task<PageResult<SessionInfo>> Own([FromQuery] PageQuery query, CancellationToken ct) =>
        repository.SessionsAsync(caller.Id, query, ct);

    [HttpGet("{userId:guid}/sessions"), Authorize(Policy = "permission:identity.sessions.manage")]
    public Task<PageResult<SessionInfo>> List(Guid userId, [FromQuery] PageQuery query, CancellationToken ct) =>
        repository.SessionsAsync(userId, query, ct);

    [HttpDelete("sessions/{id:guid}")]
    public Task<IActionResult> RevokeOwn(Guid id, CancellationToken ct) => Revoke(caller.Id,id,ct);

    [HttpDelete("{userId:guid}/sessions/{id:guid}"), Authorize(Policy = "permission:identity.sessions.manage")]
    public async Task<IActionResult> Revoke(Guid userId, Guid id, CancellationToken ct)
    {
        var session = await repository.SessionAsync(id,ct);
        if (session?.UserId != userId) return NotFound();
        repository.Audit("SessionRevoked",userId);
        await repository.RevokeAsync(id,caller.Id,"SessionRevoked",ct);
        return NoContent();
    }

    [HttpGet("/api/identity/audit"), Authorize(Policy = "permission:identity.audit.read")]
    public Task<PageResult<AuditInfo>> Audit([FromQuery] PageQuery query, CancellationToken ct) =>
        repository.AuditAsync(query,ct);
}
