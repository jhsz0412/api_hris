using System.IO.Compression;
using System.Text;

namespace Organization.Application.Services;

internal sealed record ValidatedFileType(string Extension, string ContentType);

internal static class DocumentFileValidation
{
    private const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const long MaxDocxUncompressedBytes = 100L * 1024 * 1024;
    private const int MaxDocxEntries = 2000;

    public static string SanitizeFileName(string? raw)
    {
        var name = (raw ?? string.Empty).Trim();
        var separator = name.LastIndexOfAny(['/', '\\']);
        if (separator >= 0) name = name[(separator + 1)..].Trim();
        if (name.Length == 0) throw new ArgumentException("A file name is required.");
        if (name.Length > 255) throw new ArgumentException("The file name must be at most 255 characters.");
        if (name.Any(c => char.IsControl(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|'))
            throw new ArgumentException("The file name contains invalid characters.");
        if (name is "." or ".." || name.StartsWith('.'))
            throw new ArgumentException("The file name is not valid.");
        return name;
    }

    public static ValidatedFileType Detect(byte[] content, string fileName)
    {
        var declared = Path.GetExtension(fileName).ToLowerInvariant();
        if (declared is not (".pdf" or ".jpg" or ".jpeg" or ".png" or ".docx"))
            throw new ArgumentException("Only PDF, JPEG, PNG and DOCX files are allowed.");

        if (StartsWith(content, [0x25, 0x50, 0x44, 0x46, 0x2D]))
        {
            if (declared != ".pdf") throw new ArgumentException("The file content does not match its extension.");
            return new(".pdf", "application/pdf");
        }
        if (StartsWith(content, [0xFF, 0xD8, 0xFF]))
        {
            if (declared is not (".jpg" or ".jpeg")) throw new ArgumentException("The file content does not match its extension.");
            return new(".jpg", "image/jpeg");
        }
        if (StartsWith(content, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            if (declared != ".png") throw new ArgumentException("The file content does not match its extension.");
            return new(".png", "image/png");
        }
        if (StartsWith(content, [0x50, 0x4B, 0x03, 0x04]))
        {
            if (declared != ".docx" || !IsValidDocx(content))
                throw new ArgumentException("The file is not a valid DOCX document.");
            return new(".docx", DocxContentType);
        }
        throw new ArgumentException("The file type is not supported. Upload a PDF, JPEG, PNG or DOCX file.");
    }

    private static bool StartsWith(byte[] content, ReadOnlySpan<byte> magic) =>
        content.Length >= magic.Length && content.AsSpan(0, magic.Length).SequenceEqual(magic);

    private static bool IsValidDocx(byte[] content)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read, leaveOpen: false);
            if (archive.Entries.Count is 0 or > MaxDocxEntries) return false;
            var hasContentTypes = false;
            var hasDocument = false;
            long uncompressed = 0;
            foreach (var entry in archive.Entries)
            {
                uncompressed += entry.Length;
                if (uncompressed > MaxDocxUncompressedBytes) return false;
                if (entry.FullName.Contains("..", StringComparison.Ordinal)) return false;
                if (entry.FullName == "[Content_Types].xml") hasContentTypes = true;
                if (entry.FullName == "word/document.xml") hasDocument = true;
            }
            return hasContentTypes && hasDocument;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    public static bool ContainsMalwareSignature(byte[] content, IReadOnlyCollection<byte[]> signatures)
    {
        if (content.Length == 0) return false;
        if (StartsWith(content, [0x4D, 0x5A]) || StartsWith(content, [0x7F, 0x45, 0x4C, 0x46]) ||
            StartsWith(content, [0x23, 0x21]))
            return true;
        foreach (var signature in signatures)
        {
            if (signature.Length == 0 || content.Length < signature.Length) continue;
            if (content.AsSpan().IndexOf(signature) >= 0) return true;
        }
        return false;
    }

    public static byte[] Ascii(string value) => Encoding.ASCII.GetBytes(value);
}
