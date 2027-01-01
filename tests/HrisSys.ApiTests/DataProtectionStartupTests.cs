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
    private const string PfxPassword = "test-only-pfx-password";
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
        Assert.Contains("DataProtection:EncryptionMode must be Certificate, WindowsDpapi, CertificateFile, or AesGcm", error.Message);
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

    [Theory]
    [InlineData("", PfxPassword, "absolute PFX file path")]
    [InlineData("relative/hris.pfx", PfxPassword, "absolute PFX file path")]
    [InlineData("private", "", "DataProtection:CertificatePassword")]
    [InlineData("private", PfxPassword, "readable private PFX file")]
    [InlineData("publish", PfxPassword, "outside the public web root and publish target")]
    [InlineData("web-root", PfxPassword, "outside the public web root and publish target")]
    public void CertificateFileRejectsMissingOrUnsafeSettings(string location, string password, string expected)
    {
        var webRoot = Path.Combine(_keyDirectory, "public");
        Directory.CreateDirectory(webRoot);
        var path = location switch
        {
            "private" => Path.Combine(_keyDirectory, "missing.pfx"),
            "publish" => Path.Combine(AppContext.BaseDirectory, "private", "hris.pfx"),
            "web-root" => Path.Combine(webRoot, "keys", "..", "hris.pfx"),
            _ => location
        };
        using var factory = CreatePfxFactory(path, password, webRoot: webRoot);
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains(expected, error.Message);
        Assert.DoesNotContain(PfxPassword, error.ToString());
    }

    [Theory]
    [InlineData("wrong-password", "Check the file format and DataProtection:CertificatePassword")]
    [InlineData("malformed", "Check the file format and DataProtection:CertificatePassword")]
    [InlineData("expired", "must be currently valid")]
    [InlineData("future", "must be currently valid")]
    [InlineData("no-private-key", "must contain an accessible RSA private key")]
    [InlineData("ec-key", "must contain an accessible RSA private key")]
    public void CertificateFileRejectsInvalidPfx(string invalid, string expected)
    {
        const string malformedContents = "Private file contents that must not appear in a startup error.";
        var path = Path.Combine(Directory.CreateDirectory(_keyDirectory).FullName, "data-protection.pfx");
        var now = DateTimeOffset.UtcNow;
        if (invalid == "malformed")
            File.WriteAllText(path, malformedContents);
        else if (invalid == "ec-key")
        {
            using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var request = new CertificateRequest("CN=EC Data Protection test", ec, HashAlgorithmName.SHA256);
            using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
            File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, PfxPassword));
        }
        else
        {
            var notBefore = now.AddDays(invalid == "future" ? 1 : -2);
            var notAfter = now.AddDays(invalid == "expired" ? -1 : 2);
            using var certificate = CreateRsaCertificate(notBefore, notAfter);
            using var publicOnly = X509CertificateLoader.LoadCertificate(certificate.RawData);
            File.WriteAllBytes(path, (invalid == "no-private-key" ? publicOnly : certificate)
                .Export(X509ContentType.Pfx, PfxPassword));
        }

        var password = invalid == "wrong-password" ? "incorrect-test-password" : PfxPassword;
        using var factory = CreatePfxFactory(path, password);
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains(expected, error.Message);
        if (invalid is "wrong-password" or "malformed")
        {
            var inner = Assert.IsAssignableFrom<CryptographicException>(error.InnerException);
            Assert.Contains($"EphemeralKeySet (HRESULT 0x{inner.HResult:X8})", error.Message);
        }
        Assert.DoesNotContain(password, error.ToString());
        Assert.DoesNotContain(PfxPassword, error.ToString());
        Assert.DoesNotContain(malformedContents, error.ToString());
        Assert.Empty(Directory.GetFiles(_keyDirectory, "key-*.xml"));
    }

    [Fact]
    public void CertificateFilePersistsEncryptedKeysAndReadsThemAfterRestartAndRotation()
    {
        Directory.CreateDirectory(_keyDirectory);
        var now = DateTimeOffset.UtcNow;
        var originalPath = Path.Combine(_keyDirectory, "original.pfx");
        var replacementPath = Path.Combine(_keyDirectory, "replacement.pfx");
        using var originalCertificate = CreateRsaCertificate(now.AddDays(-1), now.AddDays(7));
        using var replacementCertificate = CreateRsaCertificate(now.AddDays(-1), now.AddDays(30));
        File.WriteAllBytes(originalPath, originalCertificate.Export(X509ContentType.Pfx, PfxPassword));
        File.WriteAllBytes(replacementPath, replacementCertificate.Export(X509ContentType.Pfx, PfxPassword));

        string payload;
        using (var original = CreatePfxFactory(originalPath))
            payload = Protector(original).Protect("persisted payload");

        var originalFile = Assert.Single(Directory.GetFiles(_keyDirectory, "key-*.xml"));
        AssertEncryptedWith(originalFile, "EncryptedXmlDecryptor");
        var originalXml = File.ReadAllText(originalFile);
        Assert.Contains(Convert.ToBase64String(originalCertificate.RawData), originalXml);

        using (var restarted = CreatePfxFactory(originalPath))
            Assert.Equal("persisted payload", Protector(restarted).Unprotect(payload));

        using (var rotated = CreatePfxFactory(replacementPath, previousPath: originalPath))
        {
            Assert.Equal("persisted payload", Protector(rotated).Unprotect(payload));
            var newKey = rotated.Services.GetRequiredService<IKeyManager>()
                .CreateNewKey(DateTimeOffset.UtcNow, now.AddDays(90));
            var newFile = Path.Combine(_keyDirectory, $"key-{newKey.KeyId}.xml");
            AssertEncryptedWith(newFile, "EncryptedXmlDecryptor");
            Assert.Contains(Convert.ToBase64String(replacementCertificate.RawData), File.ReadAllText(newFile));
        }
        Assert.Equal(originalXml, File.ReadAllText(originalFile));

        using var restartedAfterRotation = CreatePfxFactory(replacementPath, previousPath: originalPath);
        Assert.Equal("persisted payload", Protector(restartedAfterRotation).Unprotect(payload));
    }

    [Theory]
    [InlineData("missing-key", "DataProtection:MasterKey")]
    [InlineData("malformed-key", "DataProtection:MasterKey")]
    [InlineData("short-key", "DataProtection:MasterKey")]
    [InlineData("invalid-id", "master key identifiers")]
    [InlineData("duplicate-id", "master key identifiers must be unique")]
    [InlineData("invalid-previous-key", "DataProtection:PreviousMasterKeys:old")]
    public void AesGcmRejectsInvalidConfiguration(string invalid, string expected)
    {
        var key = invalid switch
        {
            "missing-key" => "",
            "malformed-key" => "bad-secret-that-must-not-appear-in-errors",
            "short-key" => Convert.ToBase64String(RandomNumberGenerator.GetBytes(31)),
            _ => NewMasterKey()
        };
        using var factory = CreateAesFactory(key, configure: builder =>
        {
            if (invalid == "invalid-id") builder.UseSetting("DataProtection:MasterKeyId", "invalid/id");
            if (invalid == "duplicate-id") builder.UseSetting("DataProtection:PreviousMasterKeys:default", NewMasterKey());
            if (invalid == "invalid-previous-key") builder.UseSetting("DataProtection:PreviousMasterKeys:old", "");
        });
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains(expected, error.Message);
        if (key.Length > 0) Assert.DoesNotContain(key, error.ToString());
        Assert.Empty(Directory.GetFiles(_keyDirectory, "key-*.xml"));
    }

    [Fact]
    public void AesGcmRejectsAKeyDirectoryInTheWebRoot()
    {
        Directory.CreateDirectory(_keyDirectory);
        using var factory = CreateAesFactory(NewMasterKey(), configure: builder => builder.UseWebRoot(_keyDirectory));
        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("DataProtection:KeyDirectory must be outside the public web root and publish target", error.Message);
        Assert.Empty(Directory.GetFileSystemEntries(_keyDirectory));
    }

    [Fact]
    public void AesGcmPersistsEncryptedKeysAcrossRestartsAndUsesDifferentNonces()
    {
        var key = NewMasterKey();
        string payload;
        using (var original = CreateAesFactory(key))
        {
            payload = Protector(original).Protect("encrypted payload");
            var now = DateTimeOffset.UtcNow;
            original.Services.GetRequiredService<IKeyManager>().CreateNewKey(now.AddDays(1), now.AddDays(90));
        }

        var files = Directory.GetFiles(_keyDirectory, "key-*.xml");
        Assert.Equal(2, files.Length);
        var envelopes = files.Select(file =>
        {
            AssertEncryptedWith(file, "AesGcmXmlDecryptor");
            var document = XDocument.Load(file);
            Assert.Empty(document.Descendants("masterKey"));
            Assert.DoesNotContain(key, File.ReadAllText(file));
            return AesEnvelope(document);
        }).ToArray();
        Assert.All(envelopes, envelope =>
        {
            Assert.Equal("1", (string?)envelope.Attribute("version"));
            Assert.Equal("default", (string?)envelope.Attribute("keyId"));
            Assert.Equal(12, Convert.FromBase64String((string)envelope.Attribute("nonce")!).Length);
            Assert.Equal(16, Convert.FromBase64String((string)envelope.Attribute("tag")!).Length);
        });
        Assert.NotEqual((string?)envelopes[0].Attribute("nonce"), (string?)envelopes[1].Attribute("nonce"));

        using var restarted = CreateAesFactory(key);
        Assert.Equal("encrypted payload", Protector(restarted).Unprotect(payload));
    }

    [Fact]
    public void AesGcmRotatesMasterKeysAndRequiresThePreviousKeyForExistingEntries()
    {
        var originalKey = NewMasterKey();
        var nextKey = NewMasterKey();
        string payload;
        using (var original = CreateAesFactory(originalKey))
            payload = Protector(original).Protect("original payload");
        var originalFile = Assert.Single(Directory.GetFiles(_keyDirectory, "key-*.xml"));
        var originalXml = File.ReadAllText(originalFile);

        using (var missingPrevious = CreateAesFactory(nextKey, "next"))
        {
            var error = Assert.Throws<InvalidOperationException>(() => missingPrevious.CreateClient());
            Assert.Contains("master key required by the ring is unavailable", error.InnerException?.Message);
            Assert.Equal(originalFile, Assert.Single(Directory.GetFiles(_keyDirectory, "key-*.xml")));
        }

        using (var rotated = CreateAesFactory(nextKey, "next", originalKey))
        {
            Assert.Equal("original payload", Protector(rotated).Unprotect(payload));
            var now = DateTimeOffset.UtcNow;
            var newKey = rotated.Services.GetRequiredService<IKeyManager>().CreateNewKey(now, now.AddDays(90));
            var newFile = Path.Combine(_keyDirectory, $"key-{newKey.KeyId}.xml");
            Assert.Equal("next", (string?)AesEnvelope(XDocument.Load(newFile)).Attribute("keyId"));
        }

        using var restarted = CreateAesFactory(nextKey, "next", originalKey);
        Assert.Equal("original payload", Protector(restarted).Unprotect(payload));
        Assert.Equal(originalXml, File.ReadAllText(originalFile));
    }

    [Theory]
    [InlineData("ciphertext")]
    [InlineData("tag")]
    [InlineData("nonce")]
    [InlineData("keyId")]
    [InlineData("version")]
    [InlineData("wrong-key")]
    public void AesGcmRejectsTamperingOrWrongKeyAtStartup(string change)
    {
        var key = NewMasterKey();
        using (var original = CreateAesFactory(key))
            Protector(original).Protect("payload");
        var file = Assert.Single(Directory.GetFiles(_keyDirectory, "key-*.xml"));
        var document = XDocument.Load(file);
        var envelope = AesEnvelope(document);
        switch (change)
        {
            case "ciphertext":
                envelope.Value = ModifyBase64(envelope.Value);
                break;
            case "tag" or "nonce":
                envelope.SetAttributeValue(change, ModifyBase64((string)envelope.Attribute(change)!));
                break;
            case "keyId":
                envelope.SetAttributeValue(change, "alias");
                break;
            case "version":
                envelope.SetAttributeValue(change, "2");
                break;
        }
        document.Save(file);
        var savedXml = File.ReadAllText(file);

        // The alias deliberately uses the same key to check that the identifier itself is authenticated.
        using var restarted = CreateAesFactory(change == "wrong-key" ? NewMasterKey() : key,
            configure: builder => builder.UseSetting("DataProtection:PreviousMasterKeys:alias", key));
        var error = Assert.Throws<InvalidOperationException>(() => restarted.CreateClient());
        Assert.Contains("Could not validate the AesGcm Data Protection key ring", error.Message);
        Assert.IsAssignableFrom<CryptographicException>(error.InnerException);
        Assert.DoesNotContain(key, error.ToString());
        Assert.Equal(file, Assert.Single(Directory.GetFiles(_keyDirectory, "key-*.xml")));
        Assert.Equal(savedXml, File.ReadAllText(file));
    }

    [Fact]
    public void AesGcmRejectsAnExistingPfxRingWithoutChangingIt()
    {
        var path = Path.Combine(Directory.CreateDirectory(_keyDirectory).FullName, "old.pfx");
        var now = DateTimeOffset.UtcNow;
        using var certificate = CreateRsaCertificate(now.AddDays(-1), now.AddDays(1));
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, PfxPassword));
        using (var original = CreatePfxFactory(path))
            Protector(original).Protect("certificate payload");
        var file = Assert.Single(Directory.GetFiles(_keyDirectory, "key-*.xml"));
        var originalXml = File.ReadAllText(file);

        using var switched = CreateAesFactory(NewMasterKey());
        var error = Assert.Throws<InvalidOperationException>(() => switched.CreateClient());
        Assert.Contains("incompatible key entry", error.InnerException?.Message);
        Assert.Equal(file, Assert.Single(Directory.GetFiles(_keyDirectory, "key-*.xml")));
        Assert.Equal(originalXml, File.ReadAllText(file));
    }

    private WebApplicationFactory<Program> CreateAesFactory(string key, string id = "default",
        string? previous = null, Action<IWebHostBuilder>? configure = null) =>
        CreateFactory(_keyDirectory, "AesGcm", configure: builder =>
        {
            builder.UseSetting("DataProtection:MasterKey", key);
            builder.UseSetting("DataProtection:MasterKeyId", id);
            if (previous is not null) builder.UseSetting("DataProtection:PreviousMasterKeys:default", previous);
            configure?.Invoke(builder);
        });

    private static string NewMasterKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static XElement AesEnvelope(XDocument document) =>
        Assert.Single(document.Descendants(XName.Get("aesGcm", "urn:hrissys:data-protection")));

    private static string ModifyBase64(string original)
    {
        var bytes = Convert.FromBase64String(original);
        bytes[0] ^= 1;
        return Convert.ToBase64String(bytes);
    }

    private WebApplicationFactory<Program> CreatePfxFactory(string path, string password = PfxPassword,
        string? previousPath = null, string? webRoot = null) =>
        CreateFactory(_keyDirectory, "CertificateFile", configure: builder =>
        {
            builder.UseSetting("DataProtection:CertificatePath", path);
            builder.UseSetting("DataProtection:CertificatePassword", password);
            if (webRoot is not null) builder.UseWebRoot(webRoot);
            if (previousPath is not null)
            {
                builder.UseSetting("DataProtection:PreviousCertificates:0:Path", previousPath);
                builder.UseSetting("DataProtection:PreviousCertificates:0:Password", PfxPassword);
            }
        });

    private static X509Certificate2 CreateRsaCertificate(DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=HrisSys PFX test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(notBefore, notAfter);
    }

    private static WebApplicationFactory<Program> CreateFactory(string directory, string? mode = null,
        string? thumbprint = null, Action<IWebHostBuilder>? configure = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Organization:Enabled", "false");
            builder.UseSetting("Cors:Origin", "https://hr.example.com");
            builder.UseSetting("Jwt:SecretKey", Guid.NewGuid().ToString("N"));
            builder.UseSetting("DataProtection:KeyDirectory", directory);
            builder.UseSetting("DataProtection:CertificateThumbprint", thumbprint ?? "");
            if (mode is not null) builder.UseSetting("DataProtection:EncryptionMode", mode);
            configure?.Invoke(builder);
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
