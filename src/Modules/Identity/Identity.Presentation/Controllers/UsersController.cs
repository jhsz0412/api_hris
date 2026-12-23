using System.Security.Claims;
using Identity.Application.DTOs;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/users")]
public sealed class UsersController(AccountService accounts, AdministrationService admin) : ControllerBase
{
    private Guid UserId => Guid.Parse(User.FindFirstValue("sub")!);

    [AllowAnonymous, HttpPost("login"), EnableRateLimiting("login")]
    [ProducesResponseType<LoginResponse>(200), ProducesResponseType(401)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await accounts.LoginAsync(request, ct);
        return result is null ? Problem(statusCode: 401, title: "Invalid username or password.") : Ok(result);
    }

    [HttpGet("me")]
    public Profile Current() => new(UserId, User.Identity!.Name!,
        User.FindAll("role").Select(c => c.Value).ToArray(),
        User.FindAll("permission").Select(c => c.Value).ToArray(), User.HasClaim("mustChange", "true"),
        Guid.TryParse(User.FindFirstValue("employeeId"), out var employee) ? employee : null,
        Guid.TryParse(User.FindFirstValue("departmentId"), out var department) ? department : null);

    [HttpPost("logout"), ProducesResponseType(204)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await accounts.LogoutAsync(Guid.Parse(User.FindFirstValue("jti")!),
            DateTimeOffset.FromUnixTimeSeconds(long.Parse(User.FindFirstValue("exp")!)).UtcDateTime, ct);
        return NoContent();
    }

    [HttpPost("change-password"), ProducesResponseType(204)]
    public async Task<IActionResult> ChangePassword(PasswordRequest request, CancellationToken ct)
    {
        await accounts.ChangePasswordAsync(UserId, request, ct);
        return NoContent();
    }

    [HttpGet, Authorize(Policy = "permission:users.read")]
    public Task<IEnumerable<UserResponse>> List(CancellationToken ct) => admin.UsersAsync(ct);

    [HttpPost, Authorize(Policy = "permission:users.manage")]
    public Task<UserResponse> Create(CreateUserRequest request, CancellationToken ct) => admin.CreateUserAsync(request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:users.manage")]
    public Task<UserResponse> Update(Guid id, AccountRequest request, CancellationToken ct) =>
        admin.UpdateAsync(id, request, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:users.manage"), ProducesResponseType(204)]
    public async Task<IActionResult> Status(Guid id, StatusRequest request, CancellationToken ct)
    {
        await admin.SetStatusAsync(id, request.IsActive!.Value, request.Reason, request.RowVersion, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/roles"), Authorize(Policy = "permission:roles.manage"), ProducesResponseType(204)]
    public async Task<IActionResult> Roles(Guid id, AssignmentRequest request, CancellationToken ct)
    {
        await admin.SetRolesAsync(id, request.Ids, request.RowVersion, ct);
        return NoContent();
    }
}
