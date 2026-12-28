using EmployeeRelations.Application;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace EmployeeRelations.Infrastructure.Persistence;

public sealed class IncidentAttachmentStorage(IConfiguration config) : IIncidentAttachmentStorage
{
    private readonly string root = config["Documents:EmployeeRelationsIncidentStorage"]
        ?? Path.Combine(AppContext.BaseDirectory, "PrivateDocuments", "EmployeeRelations");

    public async Task<(string StorageKey, long FileSize)> SaveAsync(Guid companyId, Guid incidentId,
        IFormFile file, CancellationToken ct)
    {
        var directory = Path.Combine(root, companyId.ToString("D"), incidentId.ToString("D"));
        Directory.CreateDirectory(directory);
        var key = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName)}";
        await using var stream = new FileStream(Path.Combine(directory, key),
            FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        await file.CopyToAsync(stream, ct);
        return (key, stream.Length);
    }

    public async Task<(byte[] Bytes, string FileName, string ContentType)> ReadAsync(string storageKey, CancellationToken ct)
    {
        var matches = Directory.EnumerateFiles(root, storageKey, SearchOption.AllDirectories).Take(2).ToArray();
        if (matches.Length != 1) throw new KeyNotFoundException("Private incident attachment not found.");
        var fileName = Path.GetFileName(matches[0]);
        var bytes = await File.ReadAllBytesAsync(matches[0], ct);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var contentType = extension switch
        {
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "application/octet-stream"
        };
        return (bytes, fileName, contentType);
    }

    public Task RemoveAsync(string storageKey, CancellationToken ct)
    {
        var matches = Directory.EnumerateFiles(root, storageKey, SearchOption.AllDirectories).Take(2).ToArray();
        foreach (var match in matches) File.Delete(match);
        return Task.CompletedTask;
    }
}
