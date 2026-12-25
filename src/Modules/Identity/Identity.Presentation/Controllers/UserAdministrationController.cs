using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/users")]
public sealed class UserAdministrationController(AdministrationService admin) : ControllerBase
{
    private CurrentAccess Actor => HttpContext.Items[CurrentAccess.HttpContextKey] as CurrentAccess
        ?? throw new UnauthorizedAccessException();

    [HttpGet, Authorize(Policy = "permission:identity.users.read")]
    public Task<PageResult<UserResponse>> List([FromQuery] PageQuery page, CancellationToken ct) =>
        admin.UsersAsync(Actor, null, page, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:identity.users.read")]
    public async Task<UserResponse> Get(Guid id, CancellationToken ct) =>
        (await admin.UsersAsync(Actor, id, new PageQuery(PageSize: 1), ct)).Items.SingleOrDefault()
        ?? throw new KeyNotFoundException();

    [HttpPost, Authorize(Policy = "permission:identity.users.manage")]
    public Task<UserResponse> Create(CreateUserRequest request, CancellationToken ct) => admin.CreateUserAsync(Actor, request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:identity.users.manage")]
    public Task<UserResponse> Update(Guid id, AccountRequest request, CancellationToken ct) =>
        admin.UpdateAsync(Actor, id, request, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:identity.users.manage")]
    public async Task<IActionResult> Status(Guid id, StatusRequest request, CancellationToken ct)
    {
        await admin.SetStatusAsync(Actor, id, request, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/unlock"), Authorize(Policy = "permission:identity.users.manage")]
    public async Task<IActionResult> Unlock(Guid id, AccountVersionRequest request, CancellationToken ct)
    {
        await admin.UnlockAsync(Actor, id, request.RowVersion, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/invite"), Authorize(Policy = "permission:identity.users.manage")]
    public async Task<IActionResult> Invite(Guid id, AccountVersionRequest request, CancellationToken ct)
    {
        await admin.InviteAsync(Actor, id, request.RowVersion, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/roles"), Authorize(Policy = "permission:identity.users.manage"), Authorize(Policy = "permission:identity.grants.manage")]
    public async Task<IActionResult> Roles(Guid id, UserRolesRequest request, CancellationToken ct)
    {
        await admin.SetRolesAsync(Actor, id, request, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:identity.users.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await admin.DeleteUserAsync(Actor, id, ct);
        return NoContent();
    }
}
