using Identity.Application.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

public static class LoginResults
{
    public const string CookieName = "__Host-hris-refresh";
    public static CookieOptions Options(DateTime? expires = null) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/",
        Expires = expires.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(expires.Value, DateTimeKind.Utc)) : null
    };

    public static IActionResult Complete(HttpContext context, LoginResponse? result)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (result is null) return new UnauthorizedObjectResult(new ProblemDetails { Status = 401, Title = "Authentication failed." });
        if (result.ChallengeToken is not null)
            return new OkObjectResult(new { result.ChallengeToken, result.RequiresEnrollment });
        if (result.RefreshSecret is null) throw new InvalidOperationException("Missing session credential.");
        context.Response.Cookies.Append(CookieName, result.RefreshSecret, Options(result.RefreshExpiresUtc));
        // Login/refresh bootstrap identity only. /me resolves the selected company's current access.
        var user = result.User is null ? null : result.User with
            { Roles = [], Permissions = [], Grants = [], EmployeeId = null, DepartmentId = null };
        return new OkObjectResult(new { result.AccessToken, result.ExpiresUtc, User = user });
    }
}
