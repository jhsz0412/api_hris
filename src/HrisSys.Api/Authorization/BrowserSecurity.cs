using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;

namespace HrisSys.Api.Authorization;

internal static class BrowserSecurity
{
    internal static string Configure(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var development = builder.Environment.IsDevelopment();
        var origin = config["Cors:Origin"];
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || origin != uri.GetLeftPart(UriPartial.Authority)
            || uri.UserInfo.Length != 0 || uri.Host.Contains('*') ||
            !(uri.Scheme == "https" || (development && uri.Scheme == "http" && uri.IsLoopback)))
            throw new InvalidOperationException("Set Cors:Origin to the exact frontend HTTPS origin. Development also accepts loopback HTTP.");

        var protection = builder.Services.AddDataProtection().SetApplicationName("HrisSys.Identity");
        var directory = config["DataProtection:KeyDirectory"];
        if (!string.IsNullOrWhiteSpace(directory) && Path.IsPathFullyQualified(directory))
            protection.PersistKeysToFileSystem(new DirectoryInfo(directory));
        else if (!development || !string.IsNullOrEmpty(directory))
            throw new InvalidOperationException("Configure an absolute DataProtection:KeyDirectory shared by API instances.");

        var thumbprint = config["DataProtection:CertificateThumbprint"];
        if (!string.IsNullOrWhiteSpace(thumbprint))
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            var cert = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false)
                .SingleOrDefault(c => c.HasPrivateKey && c.NotBefore <= DateTime.Now && c.NotAfter > DateTime.Now)
                ?? throw new InvalidOperationException("Install the configured Data Protection certificate and private key for the API identity.");
            protection.ProtectKeysWithCertificate(cert);
        }
        else if (!development)
            throw new InvalidOperationException("Configure DataProtection:CertificateThumbprint to encrypt persisted keys.");
        return origin!;
    }

    internal static Task RequireTransport(HttpContext context, RequestDelegate next, bool development)
    {
        if (context.Request.IsHttps) return next(context);
        var peer = context.Connection.RemoteIpAddress;
        if (development && Uri.TryCreate("http://" + context.Request.Host.Value, UriKind.Absolute, out var host) &&
            host.IsLoopback && (peer == null || IPAddress.IsLoopback(peer)))
            return next(context);
        return Results.Problem(statusCode: 400, title: "HTTPS is required.").ExecuteAsync(context);
    }

    internal static Task CheckRequest(HttpContext context, RequestDelegate next, string origin)
    {
        var request = context.Request;
        var path = request.Path.Value?.TrimEnd('/').ToLowerInvariant();
        var unsafeMethod = !(HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method));
        if (context.User.HasClaim("mustChange", "true") &&
            !(HttpMethods.IsGet(request.Method) && path == "/api/users/me") &&
            !(HttpMethods.IsPost(request.Method) && path is "/api/users/change-password" or "/api/users/logout"))
            return Results.Forbid().ExecuteAsync(context);

        // A sign-in can set a cookie even when the browser sends none. Match the selected endpoint
        // as well as cookie-bearing requests. OIDC form_post is consumed by authentication middleware.
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText?.TrimStart('/');
        var usesCookies = request.Headers.ContainsKey("Cookie") || route?.StartsWith("api/sso/", StringComparison.OrdinalIgnoreCase) == true ||
            route?.ToLowerInvariant() is "api/users/login" or "api/users/refresh" or "api/users/logout" or "api/mfa/verify";
        if (unsafeMethod && (usesCookies || request.Headers.ContainsKey("Origin")) &&
            (request.Headers["X-HRIS-CSRF"].ToString() != "1" ||
            (request.Headers.ContainsKey("Origin") && request.Headers.Origin.ToString() != origin)))
            return Results.Problem(statusCode: 403, title: "Browser request verification failed.").ExecuteAsync(context);

        return next(context);
    }
}
