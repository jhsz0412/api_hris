using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/identity/audit"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuditController(IIdentityRepository repository, AuditManagementService audit) : ControllerBase
{
    private CurrentAccess Actor => HttpContext.Items[CurrentAccess.HttpContextKey] as CurrentAccess
        ?? throw new UnauthorizedAccessException();

    [HttpGet, Authorize(Policy = "permission:identity.audit.read")]
    public Task<PageResult<AuditInfo>> List([FromQuery] PageQuery query, CancellationToken ct) =>
        repository.AuditAsync(query, ct);

    [HttpGet("retention"), Authorize(Policy = "permission:identity.audit.read")]
    public Task<AuditRetentionResponse> Retention(CancellationToken ct) => audit.GetRetentionAsync(ct);

    [HttpPut("retention"), Authorize(Policy = "permission:identity.audit.manage")]
    public Task<AuditRetentionResponse> UpdateRetention(UpdateAuditRetentionRequest request, CancellationToken ct) =>
        audit.UpdateRetentionAsync(Actor, request, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:identity.audit.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await audit.DeleteEntryAsync(Actor, id, ct);
        return NoContent();
    }

    [HttpPost("purge"), Authorize(Policy = "permission:identity.audit.manage")]
    public Task<AuditPurgeResult> Purge(PurgeAuditRequest request, CancellationToken ct) =>
        audit.PurgeAsync(Actor, request, ct);

    [HttpDelete, Authorize(Policy = "permission:identity.audit.manage")]
    public Task<AuditPurgeResult> PurgeAll(CancellationToken ct) => audit.PurgeAllAsync(Actor, ct);
}
