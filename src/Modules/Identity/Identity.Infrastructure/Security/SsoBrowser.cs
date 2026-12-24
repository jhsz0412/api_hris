using System.Security.Claims;
using System.Text.Json;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;

namespace Identity.Infrastructure.Security;

internal sealed record SsoRegistration(string Name, string Authority, string ClientId, string SecretReference);
internal sealed class SsoProviders() : Dictionary<string, SsoRegistration>(StringComparer.Ordinal);

// The callback cookie contains only a protected random handle. Consuming its proof
// must be atomic even when two requests present the same cookie concurrently.
internal sealed class SsoTickets : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 10000 });
    private readonly Lock gate = new();

    public string Issue(SsoProof proof)
    {
        var handle = Guid.NewGuid().ToString("N");
        cache.Set(handle, proof, new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(2)));
        return handle;
    }

    public SsoProof? Take(string handle)
    {
        lock (gate)
        {
            var proof = cache.Get<SsoProof>(handle);
            cache.Remove(handle);
            return proof;
        }
    }

    public void Dispose() => cache.Dispose();
}

internal sealed class SsoBrowser(IHttpContextAccessor accessor, SsoTickets tickets, SsoProviders providers) : ISsoBrowser
{
    internal const string CookieScheme = "Identity.External";
    internal const string SessionKey = "link-session";
    internal const string HandleClaim = "sso-ticket";
    internal static string Scheme(string key) => $"Identity.Oidc.{key}";

    public async Task<string?> BeginAsync(string providerKey, SsoSession? linkSession)
    {
        var http = accessor.HttpContext!;
        var properties = new AuthenticationProperties();
        if (linkSession is not null)
            properties.Items[SessionKey] = JsonSerializer.Serialize(linkSession);

        await http.ChallengeAsync(Scheme(providerKey), properties);
        // Bearer-authenticated fetch cannot follow a cross-origin 302. Hand the
        // generated URL to the controller for top-level navigation by the client.
        var location = http.Response.Headers.Location.ToString();
        http.Response.Headers.Remove("Location");
        http.Response.StatusCode = StatusCodes.Status200OK;
        return Uri.TryCreate(location, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? location : null;
    }

    public async Task<SsoProof?> TakeAsync()
    {
        if (providers.Count == 0) return null;
        var http = accessor.HttpContext!;
        var result = await http.AuthenticateAsync(CookieScheme);
        await http.SignOutAsync(CookieScheme);
        return result.Principal?.FindFirstValue(HandleClaim) is { } handle ? tickets.Take(handle) : null;
    }
}
