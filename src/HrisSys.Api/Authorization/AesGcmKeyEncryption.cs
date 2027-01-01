using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Options;

namespace HrisSys.Api.Authorization;

internal sealed class AesGcmKeyEncryption : IXmlEncryptor, IDisposable
{
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const string FormatVersion = "1";
    private static readonly XName EnvelopeName = XName.Get("aesGcm", "urn:hrissys:data-protection");
    private readonly Dictionary<string, byte[]> _keys = new(StringComparer.Ordinal);
    private readonly string _activeId;

    internal static void Configure(IDataProtectionBuilder protection, IConfigurationSection settings)
    {
        protection.Services.AddSingleton(_ => new AesGcmKeyEncryption(settings));
        protection.Services.AddOptions<KeyManagementOptions>()
            .PostConfigure<AesGcmKeyEncryption>((options, encryption) =>
            {
                options.XmlEncryptor = encryption;
                options.XmlRepository = new ValidatedRepository(options.XmlRepository ??
                    throw new InvalidOperationException("AesGcm requires a persistent Data Protection key repository."), encryption);
            });
        protection.Services.AddHostedService<StartupValidation>();
    }

    private AesGcmKeyEncryption(IConfigurationSection settings)
    {
        if (!AesGcm.IsSupported)
            throw new InvalidOperationException("DataProtection:EncryptionMode AesGcm is unavailable on this platform.");

        _activeId = settings["MasterKeyId"] ?? "default";
        ValidateId(_activeId);
        try
        {
            _keys.Add(_activeId, ReadKey(settings.GetSection("MasterKey")));
            var previous = settings.GetSection("PreviousMasterKeys");
            if (!string.IsNullOrEmpty(previous.Value))
                throw new InvalidOperationException("DataProtection:PreviousMasterKeys must map key identifiers to Base64 keys.");

            foreach (var key in previous.GetChildren())
            {
                ValidateId(key.Key);
                if (_keys.ContainsKey(key.Key))
                    throw new InvalidOperationException("Data Protection master key identifiers must be unique.");
                _keys.Add(key.Key, ReadKey(key));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public EncryptedXmlInfo Encrypt(XElement plaintextElement)
    {
        var plaintext = Encoding.UTF8.GetBytes(plaintextElement.ToString(SaveOptions.DisableFormatting));
        try
        {
            var ciphertext = new byte[plaintext.Length];
            var nonce = RandomNumberGenerator.GetBytes(NonceLength);
            var tag = new byte[TagLength];
            using var aes = new AesGcm(_keys[_activeId], TagLength);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData(_activeId));
            return new EncryptedXmlInfo(new XElement(EnvelopeName,
                new XAttribute("version", FormatVersion), new XAttribute("keyId", _activeId),
                new XAttribute("nonce", Convert.ToBase64String(nonce)),
                new XAttribute("tag", Convert.ToBase64String(tag)),
                Convert.ToBase64String(ciphertext)), typeof(AesGcmXmlDecryptor));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    internal XElement Decrypt(XElement envelope)
    {
        var plaintext = DecryptBytes(envelope);
        try
        {
            using var stream = new MemoryStream(plaintext, writable: false);
            return XElement.Load(stream, LoadOptions.PreserveWhitespace);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private byte[] DecryptBytes(XElement envelope)
    {
        var id = (string?)envelope.Attribute("keyId");
        if (envelope.Name != EnvelopeName || (string?)envelope.Attribute("version") != FormatVersion ||
            envelope.HasElements || id is null)
            throw new CryptographicException("Invalid or unsupported Data Protection AES-GCM envelope.");
        if (!_keys.TryGetValue(id, out var key))
            throw new CryptographicException("A Data Protection master key required by the ring is unavailable.");

        Span<byte> nonce = stackalloc byte[NonceLength];
        Span<byte> tag = stackalloc byte[TagLength];
        if (!Convert.TryFromBase64String((string?)envelope.Attribute("nonce") ?? "", nonce, out var nonceBytes) ||
            nonceBytes != NonceLength ||
            !Convert.TryFromBase64String((string?)envelope.Attribute("tag") ?? "", tag, out var tagBytes) ||
            tagBytes != TagLength)
            throw new CryptographicException("Invalid Data Protection AES-GCM nonce or authentication tag.");

        byte[] ciphertext;
        try
        {
            ciphertext = Convert.FromBase64String(envelope.Value);
        }
        catch (FormatException)
        {
            throw new CryptographicException("Invalid Data Protection AES-GCM ciphertext encoding.");
        }

        var plaintext = new byte[ciphertext.Length];
        try
        {
            using var aes = new AesGcm(key, TagLength);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, AssociatedData(id));
            return plaintext;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw;
        }
    }

    private static byte[] AssociatedData(string id) =>
        Encoding.UTF8.GetBytes($"HrisSys.Identity/DataProtection/AesGcm/{FormatVersion}/{id}");

    private static void ValidateId(string id)
    {
        if (id.Length is < 1 or > 64 || !id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
            throw new InvalidOperationException("Data Protection master key identifiers must use 1–64 lowercase letters, digits, or hyphens.");
    }

    private static byte[] ReadKey(IConfigurationSection setting)
    {
        var key = new byte[32];
        var value = setting.Value;
        if (value is { Length: 44 } && Convert.TryFromBase64String(value, key, out var length) && length == key.Length)
            return key;
        CryptographicOperations.ZeroMemory(key);
        throw new InvalidOperationException($"Configure {setting.Path} with a dedicated 32-byte Base64 Data Protection master key.");
    }

    public void Dispose()
    {
        foreach (var key in _keys.Values) CryptographicOperations.ZeroMemory(key);
    }

    private sealed class ValidatedRepository(IXmlRepository repository, AesGcmKeyEncryption encryption) : IXmlRepository
    {
        private static readonly XName EncryptedSecret = XName.Get("encryptedSecret", "http://schemas.asp.net/2015/03/dataProtection");
        private static readonly string DecryptorPrefix = $"{typeof(AesGcmXmlDecryptor).FullName}, {typeof(AesGcmXmlDecryptor).Assembly.GetName().Name},";

        public IReadOnlyCollection<XElement> GetAllElements()
        {
            var entries = repository.GetAllElements();
            foreach (var entry in entries) Validate(entry);
            return entries;
        }

        public void StoreElement(XElement element, string friendlyName)
        {
            Validate(element);
            repository.StoreElement(element, friendlyName);
        }

        private void Validate(XElement entry)
        {
            if (entry.Name == "revocation") return;

            // AesGcm uses its own ring. Reject legacy or plaintext entries before the framework
            // can skip an unreadable key and generate a replacement.
            var secrets = entry.Descendants(EncryptedSecret).Take(2).ToArray();
            if (entry.Name != "key" || entry.Descendants("masterKey").Any() || secrets.Length != 1 ||
                (string?)secrets[0].Attribute("decryptorType") is not { } decryptor ||
                !decryptor.StartsWith(DecryptorPrefix, StringComparison.Ordinal))
                throw new CryptographicException("The AesGcm Data Protection directory contains an incompatible key entry.");

            var envelopes = secrets[0].Elements().Take(2).ToArray();
            if (envelopes.Length != 1)
                throw new CryptographicException("Invalid Data Protection AES-GCM envelope.");
            CryptographicOperations.ZeroMemory(encryption.DecryptBytes(envelopes[0]));
        }
    }

    private sealed class StartupValidation(IOptions<KeyManagementOptions> options) : IHostedLifecycleService
    {
        public Task StartingAsync(CancellationToken cancellationToken)
        {
            // Resolve configuration first so invalid settings include the setting name.
            var repository = options.Value.XmlRepository!;
            try
            {
                repository.GetAllElements();
            }
            catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException or XmlException)
            {
                throw new InvalidOperationException(
                    "Could not validate the AesGcm Data Protection key ring. Check the configured master keys and restore any incompatible or damaged files from backup.", ex);
            }
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

// Data Protection constructs the XML decryptor from the type in the persisted entry and
// passes the application service provider to its public constructor.
internal sealed class AesGcmXmlDecryptor(IServiceProvider services) : IXmlDecryptor
{
    public XElement Decrypt(XElement encryptedElement) =>
        services.GetRequiredService<AesGcmKeyEncryption>().Decrypt(encryptedElement);
}
