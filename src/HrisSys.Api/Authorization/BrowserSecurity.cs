using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Logging.Abstractions;

namespace HrisSys.Api.Authorization;

internal static class BrowserSecurity
{
    internal static (string Origin, DataProtectionCertificateFiles? CertificateFiles) Configure(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var development = builder.Environment.IsDevelopment();
        var origin = config["Cors:Origin"];
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || origin != uri.GetLeftPart(UriPartial.Authority)
            || uri.UserInfo.Length != 0 || uri.Host.Contains('*') ||
            !(uri.Scheme == "https" || (development && uri.Scheme == "http" && uri.IsLoopback)))
            throw new InvalidOperationException("Set Cors:Origin to the exact frontend HTTPS origin. Development also accepts loopback HTTP.");

        return (origin!, ConfigureDataProtection(builder, development));
    }

    private static DataProtectionCertificateFiles? ConfigureDataProtection(WebApplicationBuilder builder, bool development)
    {
        var config = builder.Configuration;
        var mode = config["DataProtection:EncryptionMode"] ?? "Certificate";
        var useDpapi = mode.Equals("WindowsDpapi", StringComparison.OrdinalIgnoreCase);
        var useCertificateFile = mode.Equals("CertificateFile", StringComparison.OrdinalIgnoreCase);
        var useAesGcm = mode.Equals("AesGcm", StringComparison.OrdinalIgnoreCase);
        if (!useDpapi && !useCertificateFile && !useAesGcm && !mode.Equals("Certificate", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("DataProtection:EncryptionMode must be Certificate, WindowsDpapi, CertificateFile, or AesGcm.");

        var protection = builder.Services.AddDataProtection().SetApplicationName("HrisSys.Identity");
        var directory = config["DataProtection:KeyDirectory"];
        var requireKeyDirectory = !development || useDpapi || useCertificateFile || useAesGcm;
        if (requireKeyDirectory || !string.IsNullOrEmpty(directory))
        {
            if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
                throw new InvalidOperationException("Configure an absolute, persistent DataProtection:KeyDirectory.");

            try
            {
                if (useAesGcm)
                    directory = DataProtectionPaths.ResolveOutsideDeployment(builder.Environment, directory, directory: true) ??
                        throw new InvalidOperationException("DataProtection:KeyDirectory must be outside the public web root and publish target.");
                var keyDirectory = new DirectoryInfo(directory);
                if (requireKeyDirectory)
                {
                    keyDirectory.Create();
                    // Verify write access without creating or changing any key files.
                    var probePath = Path.Combine(keyDirectory.FullName, $".hris-write-{Guid.NewGuid():N}.tmp");
                    using var probe = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write,
                        FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
                    probe.WriteByte(0);
                    probe.Flush();
                }
                protection.PersistKeysToFileSystem(keyDirectory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                throw new InvalidOperationException(
                    "DataProtection:KeyDirectory must be a writable directory accessible to the API identity.", ex);
            }
        }

        if (useAesGcm)
        {
            AesGcmKeyEncryption.Configure(protection, config.GetSection("DataProtection"));
            return null;
        }

        if (useCertificateFile)
            return DataProtectionCertificateFiles.Configure(builder, protection);

        if (useDpapi)
        {
            if (!OperatingSystem.IsWindows())
                throw new InvalidOperationException("DataProtection:EncryptionMode WindowsDpapi requires Windows.");

            try
            {
                // Check the current identity's DPAPI access even when the ring already has an active key.
                var probe = new XElement("probe", "HrisSys");
                var encryptor = new DpapiXmlEncryptor(protectToLocalMachine: false, NullLoggerFactory.Instance);
                var encrypted = encryptor.Encrypt(probe);
                if (!XNode.DeepEquals(probe, new DpapiXmlDecryptor().Decrypt(encrypted.EncryptedElement)))
                    throw new CryptographicException("The Windows DPAPI round-trip check failed.");
            }
            catch (CryptographicException ex)
            {
                throw new InvalidOperationException(
                    "WindowsDpapi could not protect and unprotect data. Use a stable IIS identity with an accessible, loaded user profile.", ex);
            }

            protection.ProtectKeysWithDpapi();
            return null;
        }

        var thumbprint = config["DataProtection:CertificateThumbprint"];
        if (!string.IsNullOrWhiteSpace(thumbprint))
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            try
            {
                store.Open(OpenFlags.ReadOnly);
            }
            catch (Exception ex) when (ex is CryptographicException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException("Open the CurrentUser/My certificate store for the API identity to use Data Protection Certificate mode.", ex);
            }
            var cert = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false)
                .SingleOrDefault(c => c.HasPrivateKey && c.NotBefore <= DateTime.Now && c.NotAfter > DateTime.Now)
                ?? throw new InvalidOperationException("Install the configured Data Protection certificate and private key for the API identity.");
            protection.ProtectKeysWithCertificate(cert);
        }
        else if (!development)
            throw new InvalidOperationException("Configure DataProtection:CertificateThumbprint to encrypt persisted keys in Certificate mode.");

        return null;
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
