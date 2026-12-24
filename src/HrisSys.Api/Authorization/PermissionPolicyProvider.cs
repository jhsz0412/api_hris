using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Identity.Application.Interfaces;

namespace HrisSys.Api.Authorization;

public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        const string prefix = "permission:";
        if (!policyName.StartsWith(prefix, StringComparison.Ordinal)) return base.GetPolicyAsync(policyName);

        var code = policyName[prefix.Length..];
        var policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireClaim("permission", code);
        if (code != "identity.users.read") policy.RequireClaim("principal_type", "human");
        return Task.FromResult<AuthorizationPolicy?>(policy.Build());
    }
    internal static bool IsRecent(AuthorizationHandlerContext context)
    {
        if (context.Resource is not HttpContext http || http.Items[CurrentAccess.HttpContextKey] is not CurrentAccess access ||
            access.SessionId == null || access.MustChangePassword) return false;
        var now = http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var age = now - access.AuthenticatedAtUtc;
        return age >= TimeSpan.Zero && age <= TimeSpan.FromMinutes(http.RequestServices.GetRequiredService<IdentitySettings>().RecentMinutes);
    }
}
