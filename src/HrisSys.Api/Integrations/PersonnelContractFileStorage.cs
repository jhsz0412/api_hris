using Organization.Application.Interfaces;
using Organization.Application.Services;
using PersonnelManagement.Application;

namespace HrisSys.Api.Integrations;

/// <summary>Reuses Organization's private storage, format validation and scanning pipeline.</summary>
public sealed class PersonnelContractFileStorage(IFileStorage storage, IFileMalwareScanner scanner,
    DocumentStorageSettings settings) : IContractFileStorage
{
    public async Task<StoredContractFile> SaveAsync(Guid companyId, Guid contractId, ContractUpload file, CancellationToken ct)
    {
        if (file.Length <= 0 || file.Length > settings.MaxFileSizeBytes)
            throw new ArgumentException("File is empty or exceeds the configured document size limit.");
        var name = DocumentFileValidation.SanitizeFileName(file.FileName);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int count;
        while ((count = await file.Content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + count > settings.MaxFileSizeBytes)
                throw new ArgumentException("File exceeds the configured document size limit.");
            buffer.Write(chunk, 0, count);
        }
        if (buffer.Length == 0) throw new ArgumentException("File is empty.");
        var content = buffer.ToArray();
        var type = DocumentFileValidation.Detect(content, name);
        using var scanStream = new MemoryStream(content, false);
        if ((await scanner.ScanAsync(scanStream, name, type.ContentType, ct)).Verdict != FileScanVerdict.Clean)
            throw new ArgumentException("The file failed the security scan and was not accepted.");
        var key = $"contracts/{companyId:N}/{contractId:N}/{Guid.NewGuid():N}{type.Extension}";
        using var saveStream = new MemoryStream(content, false);
        try { await storage.SaveAsync(key, saveStream, ct); }
        catch
        {
            try { await storage.DeleteAsync(key, CancellationToken.None); } catch { }
            throw;
        }
        return new(key, name, type.ContentType, content.Length);
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken ct) => storage.OpenReadAsync(key, ct);
    public Task DeleteAsync(string key, CancellationToken ct) => storage.DeleteAsync(key, ct);
}
