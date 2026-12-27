using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/users"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UsersController(AccountService accounts, CurrentAccess caller, IdentitySettings settings) : ControllerBase
{
    [AllowAnonymous, HttpPost("login"), EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct) =>
        LoginResults.Complete(HttpContext, await accounts.LoginAsync(request, ct));

    [AllowAnonymous, HttpPost("refresh"), EnableRateLimiting("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct) =>
        LoginResults.Complete(HttpContext, await accounts.RefreshAsync(Request.Cookies[LoginResults.CookieName], ct));

    [HttpGet("me")]
    public Profile Current() => new(caller.Id, caller.Username, caller.Roles,
        caller.Grants.Select(x => x.Permission).Distinct().Order().ToArray(), caller.MustChangePassword,
        caller.EmployeeId, caller.DepartmentId) { DefaultCompanyId = caller.DefaultCompanyId };

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await accounts.LogoutAsync(caller.Id, caller.SessionId!.Value, ct);
        return End();
    }

    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        await accounts.LogoutAllAsync(caller.Id, ct);
        return End();
    }

    [HttpPost("change-password"), EnableRateLimiting("login")]
    public async Task<IActionResult> ChangePassword(PasswordRequest request, CancellationToken ct)
    {
        if (DateTime.UtcNow - caller.AuthenticatedAtUtc > TimeSpan.FromMinutes(settings.RecentMinutes)) return Forbid();
        await accounts.ChangePasswordAsync(caller.Id, request, ct);
        return End();
    }

    private IActionResult End()
    {
        Response.Cookies.Delete(LoginResults.CookieName, LoginResults.Options());
        return NoContent();
    }
}
