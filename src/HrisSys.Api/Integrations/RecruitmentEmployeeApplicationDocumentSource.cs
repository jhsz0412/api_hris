using Organization.Application.Services;
using Recruitment.Application;

namespace HrisSys.Api.Integrations;

internal sealed class RecruitmentEmployeeApplicationDocumentSource(EmployeeDocumentService documents)
    : IEmployeeApplicationDocumentSource, IHiredCandidateEmployeeFileAccess
{
    public Task EnsureEmployeeFileAccessAsync(Guid employeeId, CancellationToken ct) =>
        documents.EnsureEmployeeDocumentAccessAsync(employeeId, ct);

    public async Task<EmployeeApplicationDocumentItem> GetAsync(Guid employeeId, Guid documentId, Guid versionId,
        CancellationToken ct)
    {
        var document = await documents.GetAsync(employeeId, documentId, ct);
        var version = document.Versions.SingleOrDefault(item => item.Id == versionId)
            ?? throw new KeyNotFoundException();
        return new(document.Id, version.Id, document.DocumentTypeName, version.OriginalFileName,
            version.ContentType, version.FileSize, document.VerificationStatus, document.ExpirationDate);
    }

    public async Task<EmployeeApplicationDocumentContent> ContentAsync(Guid employeeId, Guid documentId,
        Guid versionId, CancellationToken ct)
    {
        var document = await documents.GetContentAsync(employeeId, documentId, versionId, ct);
        return new(document.Content, document.ContentType, document.FileName, document.FileSize);
    }
}
