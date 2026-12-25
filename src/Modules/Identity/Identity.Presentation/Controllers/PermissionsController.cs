using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/permissions")]
public sealed class PermissionsController(AdministrationService admin) : ControllerBase
{
    private CurrentAccess Actor => HttpContext.Items[CurrentAccess.HttpContextKey] as CurrentAccess
        ?? throw new UnauthorizedAccessException();

    [HttpGet, Authorize(Policy = "permission:identity.permissions.read")]
    public Task<PermissionResponse[]> List(CancellationToken ct) => admin.PermissionsAsync(Actor, ct);

    [HttpPost, Authorize(Policy = "permission:identity.permissions.manage")]
    public Task<PermissionResponse> Create(CreatePermissionRequest request, CancellationToken ct) =>
        admin.CreatePermissionAsync(Actor, request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:identity.permissions.manage")]
    public Task<PermissionResponse> Update(Guid id, UpdatePermissionRequest request, CancellationToken ct) =>
        admin.UpdatePermissionAsync(Actor, id, request, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:identity.permissions.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await admin.DeletePermissionAsync(Actor, id, ct);
        return NoContent();
    }
}
