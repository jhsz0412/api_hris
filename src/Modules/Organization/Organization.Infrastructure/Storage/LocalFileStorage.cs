using Organization.Application.Interfaces;

namespace Organization.Infrastructure.Storage;

/// <summary>Stores private personnel documents on the local file system outside any public web root.</summary>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _rootPath;

    public LocalFileStorage(DocumentStorageSettings settings, string contentRootPath)
    {
        var configured = settings.StoragePath;
        var root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(contentRootPath, "App_Data", "employee-documents")
            : Path.IsPathRooted(configured) ? configured : Path.Combine(contentRootPath, configured);
        _rootPath = Path.GetFullPath(root);
    }

    public async Task SaveAsync(string storageKey, Stream content, CancellationToken ct)
    {
        var path = Resolve(storageKey);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             81920, FileOptions.Asynchronous))
            {
                await content.CopyToAsync(file, ct);
            }
            File.Move(temporary, path, overwrite: false);
        }
        catch
        {
            try
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            catch
            {
                // Do not mask the original storage failure.
            }
            throw;
        }
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct)
    {
        var path = Resolve(storageKey);
        if (!File.Exists(path)) return Task.FromResult<Stream?>(null);
        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct)
    {
        var path = Resolve(storageKey);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    private string Resolve(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || storageKey.Length > 500)
            throw new ArgumentException("Invalid storage key.");
        var segments = storageKey.Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment is "." or ".." || segment.Contains('\\') ||
                segment.Contains(':') || segment.Any(char.IsControl)))
            throw new ArgumentException("Invalid storage key.");
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath,
            storageKey.Replace('/', Path.DirectorySeparatorChar)));
        var rootWithSeparator = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath : _rootPath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid storage key.");
        return fullPath;
    }
}
