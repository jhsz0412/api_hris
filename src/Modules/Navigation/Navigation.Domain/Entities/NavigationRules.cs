using System.Text.RegularExpressions;

namespace Navigation.Domain.Entities;

public static partial class NavigationRules
{
    [GeneratedRegex(@"\A[a-z0-9]+(?:[._-][a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"\A[A-Z][A-Za-z0-9]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex IconPattern();

    public static string NormalizeCode(string? code, string field = "Code")
    {
        var value = code?.Trim().ToLowerInvariant() ?? "";
        if (value.Length is < 1 or > 64 || !CodePattern().IsMatch(value))
            throw new ArgumentException($"{field} must be 1 to 64 lowercase letters, digits, dots, underscores or hyphens.");
        return value;
    }

    public static string NormalizeLabel(string? label)
    {
        var value = label?.Trim() ?? "";
        if (value.Length is < 1 or > 100)
            throw new ArgumentException("Label is required and must be at most 100 characters.");
        return value;
    }

    public static string? NormalizeText(string? text, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim();
        if (value.Length > maxLength)
            throw new ArgumentException($"{field} must be at most {maxLength} characters.");
        return value;
    }

    public static string NormalizeIcon(string? icon)
    {
        var value = icon?.Trim() ?? "";
        if (value.Length is < 1 or > 64 || !IconPattern().IsMatch(value))
            throw new ArgumentException("Icon must be a Lucide icon name in PascalCase containing letters and digits.");
        return value;
    }

    public static string NormalizeRoute(string? route)
    {
        var value = route?.Trim() ?? "";
        if (value.Length is < 1 or > 256 || !value.StartsWith('/') || value.StartsWith("//", StringComparison.Ordinal) ||
            value.Any(char.IsWhiteSpace) || value.Contains('?') || value.Contains('#'))
            throw new ArgumentException("Route must be a registered internal path starting with '/'.");
        return value;
    }

    public static string NormalizeExternalUrl(string? url)
    {
        var value = url?.Trim() ?? "";
        if (value.Length is < 1 or > 2048 || value.Any(char.IsControl) || value.Any(char.IsWhiteSpace) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrWhiteSpace(uri.Host) || uri.IsLoopback)
            throw new ArgumentException("External URL must be an absolute HTTPS URL without credentials or loopback hosts.");
        return value;
    }

    public static string NormalizePermissionCode(string? code)
    {
        var value = code?.Trim() ?? "";
        if (value.Length is < 1 or > 128)
            throw new ArgumentException("Permission codes must be 1 to 128 characters.");
        return value;
    }
}
