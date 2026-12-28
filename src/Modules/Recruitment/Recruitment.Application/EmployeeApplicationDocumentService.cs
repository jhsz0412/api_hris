namespace Recruitment.Application;

public sealed class EmployeeApplicationDocumentService(
    IRecruitmentAccess access,
    ICareersRepository careers,
    IEmployeeApplicationDocumentSource documents)
{
    public async Task<EmployeeApplicationDocumentItem[]> ListAsync(Guid applicationId, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.CandidatesRead, false);
        var application = await careers.ApplicationAsync(actor.CompanyId, applicationId, ct)
            ?? throw new KeyNotFoundException();
        if (!application.IsActive || application.CurrentStage().Code != "PRE_EMPLOYMENT")
            throw new KeyNotFoundException();
        var links = await careers.EmployeeDocumentsAsync(actor.CompanyId, applicationId, ct);
        return await Task.WhenAll(links.Select(link =>
            documents.GetAsync(link.EmployeeId, link.DocumentId, link.VersionId, ct)));
    }

    public async Task<EmployeeApplicationDocumentContent> ContentAsync(Guid applicationId, Guid documentId,
        Guid versionId, CancellationToken ct)
    {
        var actor = access.RequireCompany(RecruitmentPermissions.CandidatesRead, false);
        var application = await careers.ApplicationAsync(actor.CompanyId, applicationId, ct)
            ?? throw new KeyNotFoundException();
        if (!application.IsActive || application.CurrentStage().Code != "PRE_EMPLOYMENT")
            throw new KeyNotFoundException();
        var links = await careers.EmployeeDocumentsAsync(actor.CompanyId, applicationId, ct);
        var link = links.SingleOrDefault(item => item.DocumentId == documentId && item.VersionId == versionId)
            ?? throw new KeyNotFoundException();
        return await documents.ContentAsync(link.EmployeeId, link.DocumentId, link.VersionId, ct);
    }
}
