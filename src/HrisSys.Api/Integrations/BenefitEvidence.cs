using Benefits.Application;
using Organization.Application.Services;

namespace HrisSys.Api.Integrations;

internal sealed class EmployeeFileBenefitEvidence(EmployeeDocumentService documents) : IBenefitEvidence
{
    public async Task<BenefitEvidence[]> ListAsync(Guid employee, bool self, CancellationToken ct)
    {
        var records = self ? await documents.ListSelfAsync(ct) : await documents.ListAsync(employee, ct);
        return records.Where(x => x.EmployeeId == employee && x.Status == "Active")
            .SelectMany(x => x.Versions.Select(version => new BenefitEvidence(x.Id, version.Id, version.OriginalFileName)))
            .ToArray();
    }
}
