namespace HrisSys.Api.Authorization;

internal static class DataProtectionPaths
{
    internal static string? ResolveOutsideDeployment(IWebHostEnvironment environment, string path, bool directory)
    {
        path = NormalizePath(path);
        var resolvedPath = ResolveLinks(path, directory);
        // IIS can serve directly from the content root. The binaries may have a different root.
        foreach (var root in new[] { environment.ContentRootPath, environment.WebRootPath, AppContext.BaseDirectory })
        {
            if (string.IsNullOrEmpty(root)) continue;
            var fullRoot = NormalizePath(root);
            if (IsWithin(fullRoot, path) || IsWithin(ResolveLinks(fullRoot, directory: true), resolvedPath))
                return null;
        }
        return resolvedPath;
    }

    private static bool IsWithin(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static string NormalizePath(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            path = path.Replace('/', '\\');
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                path = @"\\" + path[8..];
            else if (path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.Length >= 7 &&
                char.IsAsciiLetter(path[4]) && path[5] == ':' && path[6] == '\\')
                path = path[4..];
            else if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
                throw new NotSupportedException("A local or UNC file path is required.");
        }
        return Path.GetFullPath(path);
    }

    private static string ResolveLinks(string path, bool directory, int remainingLinks = 40)
    {
        if (remainingLinks == 0) throw new IOException("Too many symbolic links in the Data Protection path.");

        path = Path.TrimEndingDirectorySeparator(path);
        var parent = Path.GetDirectoryName(path);
        if (parent is null) return path;

        var resolvedParent = ResolveLinks(parent, directory: true, remainingLinks);
        var resolvedPath = Path.Combine(resolvedParent, Path.GetFileName(path));
        FileSystemInfo item = directory ? new DirectoryInfo(resolvedPath) : new FileInfo(resolvedPath);
        return item.LinkTarget is { } target
            ? ResolveLinks(NormalizePath(Path.IsPathFullyQualified(target) ? target : Path.Combine(resolvedParent, target)),
                directory, remainingLinks - 1)
            : resolvedPath;
    }
}
