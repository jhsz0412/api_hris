using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/roles")]
public sealed class RolesController(AdministrationService admin) : ControllerBase
{
    private CurrentAccess Actor => HttpContext.Items[CurrentAccess.HttpContextKey] as CurrentAccess
        ?? throw new UnauthorizedAccessException();

    [HttpGet, Authorize(Policy = "permission:identity.roles.read")]
    public Task<RoleResponse[]> List(CancellationToken ct) => admin.RolesAsync(Actor, ct);

    [HttpPost, Authorize(Policy = "permission:identity.roles.manage")]
    public Task<RoleResponse> Create(NameRequest request, CancellationToken ct) => admin.CreateRoleAsync(Actor, request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:identity.roles.manage"), Authorize(Policy = "permission:identity.grants.manage")]
    public Task<RoleResponse> Update(Guid id, EditRoleRequest request, CancellationToken ct) => admin.UpdateRoleAsync(Actor, id, request, ct);

    [HttpPut("{id:guid}/permissions"), Authorize(Policy = "permission:identity.roles.manage"), Authorize(Policy = "permission:identity.grants.manage")]
    public async Task<IActionResult> Permissions(Guid id, AssignmentRequest request, CancellationToken ct)
    {
        await admin.SetPermissionsAsync(Actor, id, request, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:identity.roles.manage"), Authorize(Policy = "permission:identity.grants.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await admin.DeleteRoleAsync(Actor, id, ct);
        return NoContent();
    }
}
