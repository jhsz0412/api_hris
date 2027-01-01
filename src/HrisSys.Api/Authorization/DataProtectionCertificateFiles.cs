using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;

namespace HrisSys.Api.Authorization;

internal sealed class DataProtectionCertificateFiles : IDisposable
{
    private readonly List<X509Certificate2> _certificates = [];

    internal static DataProtectionCertificateFiles Configure(WebApplicationBuilder builder, IDataProtectionBuilder protection)
    {
        var files = new DataProtectionCertificateFiles();
        try
        {
            var settings = builder.Configuration.GetSection("DataProtection");
            var active = files.Load(builder.Environment, settings.GetSection("CertificatePath"),
                settings.GetSection("CertificatePassword"), active: true);
            protection.ProtectKeysWithCertificate(active);

            foreach (var previous in settings.GetSection("PreviousCertificates").GetChildren())
            {
                var certificate = files.Load(builder.Environment, previous.GetSection("Path"),
                    previous.GetSection("Password"), active: false);
                protection.UnprotectKeysWithAnyCertificate(certificate);
            }
            return files;
        }
        catch
        {
            files.Dispose();
            throw;
        }
    }

    private X509Certificate2 Load(IWebHostEnvironment environment, IConfigurationSection pathSetting,
        IConfigurationSection passwordSetting, bool active)
    {
        var path = pathSetting.Value;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new InvalidOperationException($"Configure {pathSetting.Path} as an absolute PFX file path.");

        var password = passwordSetting.Value;
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException($"Configure {passwordSetting.Path} with the PFX password.");

        try
        {
            path = DataProtectionPaths.ResolveOutsideDeployment(environment, path, directory: false) ??
                throw new InvalidOperationException($"{pathSetting.Path} must be outside the public web root and publish target.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InvalidOperationException($"Verify that {pathSetting.Path} points to a readable private PFX file.");
        }

        byte[] pfx;
        try
        {
            pfx = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Verify that {pathSetting.Path} points to a readable private PFX file.");
        }

        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12(pfx, password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException(
                $"Could not load the PFX from {pathSetting.Path} with EphemeralKeySet (HRESULT 0x{ex.HResult:X8}). " +
                $"Check the file format and {passwordSetting.Path}.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }

        _certificates.Add(certificate);
        var now = DateTime.UtcNow;
        if (active && (certificate.NotBefore.ToUniversalTime() > now || certificate.NotAfter.ToUniversalTime() <= now))
            throw new InvalidOperationException($"The certificate at {pathSetting.Path} must be currently valid.");

        try
        {
            using var publicKey = certificate.GetRSAPublicKey();
            using var privateKey = certificate.GetRSAPrivateKey();
            if (publicKey is null || privateKey is null)
                throw new InvalidOperationException($"The PFX at {pathSetting.Path} must contain an accessible RSA private key.");

            var probe = RandomNumberGenerator.GetBytes(32);
            var encrypted = publicKey.Encrypt(probe, RSAEncryptionPadding.Pkcs1);
            if (!probe.AsSpan().SequenceEqual(privateKey.Decrypt(encrypted, RSAEncryptionPadding.Pkcs1)))
                throw new CryptographicException("The RSA round-trip check failed.");
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException($"The RSA private key at {pathSetting.Path} must support encryption and decryption.");
        }
        return certificate;
    }

    public void Dispose()
    {
        foreach (var certificate in _certificates) certificate.Dispose();
    }
}
