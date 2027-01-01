using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace HrisSys.ApiTests;

public sealed class DataProtectionStartupTests : IDisposable
{
    private readonly string _keyDirectory = Path.Combine(Path.GetTempPath(), $"hris-keys-{Guid.NewGuid():N}");

    [Theory]
    [InlineData("")]
    [InlineData("relative/keys")]
    public void ProductionRequiresAnAbsoluteKeyDirectory(string directory)
    {
        using var factory = CreateFactory(directory);
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("absolute, persistent DataProtection:KeyDirectory", error.Message);
    }

    [Fact]
    public void ProductionRejectsAnUnusableKeyDirectory()
    {
        Directory.CreateDirectory(_keyDirectory);
        var file = Path.Combine(_keyDirectory, "file");
        File.WriteAllText(file, "A file cannot hold the key ring.");
        using var factory = CreateFactory(file);
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("DataProtection:KeyDirectory must be a writable directory", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("None")]
    [InlineData("1")]
    public void ProductionRejectsUnknownEncryptionModes(string mode)
    {
        using var factory = CreateFactory(_keyDirectory, mode);
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("DataProtection:EncryptionMode must be Certificate or WindowsDpapi", error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Certificate")]
    public void CertificateModeRequiresAThumbprintInProduction(string? mode)
    {
        using var factory = CreateFactory(_keyDirectory, mode);
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("Configure DataProtection:CertificateThumbprint", error.Message);
        Assert.Empty(Directory.GetFileSystemEntries(_keyDirectory));
    }

    [Fact]
    public void WindowsDpapiRequiresWindowsAndPersistsEncryptedKeysOnWindows()
    {
        using var factory = CreateFactory(_keyDirectory, "WindowsDpapi", "unused-in-dpapi-mode");
        if (!OperatingSystem.IsWindows())
        {
            var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
            Assert.Contains("WindowsDpapi requires Windows", error.Message);
            return;
        }

        var payload = Protector(factory).Protect("protected payload");
        var keyFile = Assert.Single(Directory.GetFiles(_keyDirectory));
        AssertEncryptedWith(keyFile, nameof(DpapiXmlDecryptor));

        using var restarted = CreateFactory(_keyDirectory, "WindowsDpapi");
        Assert.Equal("protected payload", Protector(restarted).Unprotect(payload));
        Assert.Equal(keyFile, Assert.Single(Directory.GetFiles(_keyDirectory)));
    }

    [Fact]
    public void WindowsDpapiCanReadExistingCertificateProtectedKeys()
    {
        if (!OperatingSystem.IsWindows()) return;

        using var key = CngKey.Create(CngAlgorithm.Rsa, $"HrisSys-Test-{Guid.NewGuid():N}");
        try
        {
            using var rsa = new RSACng(key);
            var request = new CertificateRequest("CN=HrisSys Data Protection test", rsa, HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            var now = DateTimeOffset.UtcNow;
            using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            store.Add(certificate);
            try
            {
                using var original = CreateFactory(_keyDirectory, "Certificate", certificate.Thumbprint);
                var payload = Protector(original).Protect("certificate-protected payload");
                var originalFile = Assert.Single(Directory.GetFiles(_keyDirectory, "key-*.xml"));
                AssertEncryptedWith(originalFile, "EncryptedXmlDecryptor");
                var originalXml = File.ReadAllText(originalFile);

                using var switched = CreateFactory(_keyDirectory, "WindowsDpapi");
                Assert.Equal("certificate-protected payload", Protector(switched).Unprotect(payload));
                var newKey = switched.Services.GetRequiredService<IKeyManager>().CreateNewKey(now, now.AddDays(90));
                AssertEncryptedWith(Path.Combine(_keyDirectory, $"key-{newKey.KeyId}.xml"), nameof(DpapiXmlDecryptor));
                Assert.Equal(originalXml, File.ReadAllText(originalFile));
            }
            finally
            {
                store.Remove(certificate);
            }
        }
        finally
        {
            key.Delete();
        }
    }

    private static WebApplicationFactory<Program> CreateFactory(string directory, string? mode = null, string? thumbprint = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Organization:Enabled", "false");
            builder.UseSetting("Cors:Origin", "https://hr.example.com");
            builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString("N"));
            builder.UseSetting("DataProtection:KeyDirectory", directory);
            builder.UseSetting("DataProtection:CertificateThumbprint", thumbprint ?? "");
            if (mode is not null) builder.UseSetting("DataProtection:EncryptionMode", mode);
        });

    private static IDataProtector Protector(WebApplicationFactory<Program> factory) =>
        factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("HrisSys.Tests.KeyCompatibility");

    private static void AssertEncryptedWith(string path, string decryptor)
    {
        XNamespace dataProtection = "http://schemas.asp.net/2015/03/dataProtection";
        var encrypted = Assert.Single(XDocument.Load(path).Descendants(dataProtection + "encryptedSecret"));
        Assert.Contains($".{decryptor},", encrypted.Attribute("decryptorType")?.Value);
    }

    public void Dispose()
    {
        if (Directory.Exists(_keyDirectory)) Directory.Delete(_keyDirectory, recursive: true);
    }
}
