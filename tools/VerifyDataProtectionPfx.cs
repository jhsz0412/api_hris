#:property TargetFramework=net10.0
#:property PublishAot=false

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

if (args.Length != 1 || !Path.IsPathFullyQualified(args[0]))
{
    Console.Error.WriteLine("Pass the absolute path to the PFX as the only argument.");
    return 2;
}

var password = ReadPassword();
if (string.IsNullOrWhiteSpace(password))
{
    Console.Error.WriteLine("A PFX password is required.");
    return 2;
}

Console.WriteLine(RuntimeInformation.FrameworkDescription);
byte[] pfx;
try
{
    pfx = File.ReadAllBytes(args[0]);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
{
    Console.Error.WriteLine("Could not read the PFX file.");
    return 1;
}

try
{
    using var certificate = X509CertificateLoader.LoadPkcs12(pfx, password, X509KeyStorageFlags.EphemeralKeySet);
    Console.WriteLine("PKCS#12 import with EphemeralKeySet succeeded.");
}
catch (CryptographicException ex)
{
    Console.Error.WriteLine($"PKCS#12 import with EphemeralKeySet failed (HRESULT 0x{ex.HResult:X8}).");
    return 1;
}
finally
{
    CryptographicOperations.ZeroMemory(pfx);
}
return 0;

static string? ReadPassword()
{
    if (Console.IsInputRedirected) return Console.ReadLine();

    Console.Write("PFX password (input hidden): ");
    var password = new StringBuilder();
    for (var key = Console.ReadKey(intercept: true); key.Key != ConsoleKey.Enter; key = Console.ReadKey(intercept: true))
    {
        if (key.Key == ConsoleKey.Backspace && password.Length > 0)
            password.Length--;
        else if (!char.IsControl(key.KeyChar))
            password.Append(key.KeyChar);
    }
    Console.WriteLine();
    return password.ToString();
}
