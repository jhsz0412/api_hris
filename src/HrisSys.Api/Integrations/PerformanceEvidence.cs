using Organization.Application.Services;
using Performance.Application;

namespace HrisSys.Api.Integrations;

internal sealed class EmployeeFilePerformanceEvidence(EmployeeDocumentService documents) : IPerformanceEvidence
{
    public async Task<PerformanceEvidence[]> ListAsync(Guid employee, bool self, CancellationToken ct)
    {
        try
        {
            var records = self ? await documents.ListSelfAsync(ct) : await documents.ListAsync(employee, ct);
            return records.Where(x => x.EmployeeId == employee && x.Status == "Active")
                .SelectMany(x => x.Versions.Select(version => new PerformanceEvidence(x.Id, version.Id, version.OriginalFileName)))
                .ToArray();
        }
        catch (Exception error) when (error is UnauthorizedAccessException or KeyNotFoundException)
        {
            return [];
        }
    }
}
