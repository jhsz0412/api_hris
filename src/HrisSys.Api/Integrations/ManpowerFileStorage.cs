using Organization.Application.Interfaces;
using Organization.Application.Services;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class ManpowerFileStorage(IFileStorage storage, IFileMalwareScanner scanner, DocumentStorageSettings settings)
    : IManpowerFileStorage
{
    public async Task<StoredManpowerFile> SaveAsync(Guid companyId, Guid requestId, ManpowerUpload upload, CancellationToken ct)
    {
        if (upload.Length <= 0 || upload.Length > settings.MaxFileSizeBytes)
            throw new ArgumentException("File is empty or exceeds the configured document size limit.");
        var name = DocumentFileValidation.SanitizeFileName(upload.FileName);
        using var buffer = new MemoryStream();
        var bytes = new byte[81920];
        int read;
        while ((read = await upload.Content.ReadAsync(bytes, ct)) != 0)
        {
            if (buffer.Length + read > settings.MaxFileSizeBytes) throw new ArgumentException("File exceeds the configured document size limit.");
            buffer.Write(bytes, 0, read);
        }
        if (buffer.Length == 0) throw new ArgumentException("File is empty.");
        var detected = DocumentFileValidation.Detect(buffer.ToArray(), name);
        buffer.Position = 0;
        if ((await scanner.ScanAsync(buffer, name, detected.ContentType, ct)).Verdict != FileScanVerdict.Clean)
            throw new ArgumentException("The file failed the security scan and was not accepted.");
        buffer.Position = 0;
        var key = $"recruitment/{companyId:N}/manpower/{requestId:N}/{Guid.NewGuid():N}{detected.Extension}";
        try { await storage.SaveAsync(key, buffer, ct); }
        catch
        {
            try { await storage.DeleteAsync(key, CancellationToken.None); } catch { }
            throw;
        }
        return new(key, name, detected.ContentType, buffer.Length);
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken ct) => storage.OpenReadAsync(key, ct);
    public Task DeleteAsync(string key, CancellationToken ct) => storage.DeleteAsync(key, ct);
}
