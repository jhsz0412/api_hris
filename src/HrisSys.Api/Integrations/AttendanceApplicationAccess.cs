using Identity.Application.Interfaces;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Scheduling.Application;
using Scheduling.Domain;
using Timekeeping.Application;

namespace HrisSys.Api.Integrations;

internal sealed class AttendanceApplicationAccess(CurrentAccess current, ICompanyContext companies) : IAttendanceApplicationAccess
{
    public TimekeepingActor Require(string permission, bool write)
    {
        if (companies.ReadCompanyIds.Count != 1) throw new ArgumentException("Select exactly one company for attendance applications.");
        if (companies.CompanyId is not Guid company || current.SessionId is null || current.MustChangePassword ||
            !(write ? companies.CanWriteCompany(company) : companies.CanReadCompany(company)) ||
            !(current.HasGlobal(permission) || current.Grants.Any(grant => grant.CompanyId == company && grant.Permission == permission)))
            throw new UnauthorizedAccessException();
        return new(company, current.Id, current.EmployeeId);
    }
}

internal sealed class AttendanceEmployeeEvidence(EmployeeDocumentService documents) : IAttendanceEvidence, IScheduleChangeEvidence
{
    public async Task<AttendanceEvidence[]> ListAsync(Guid employeeId, bool self, CancellationToken ct)
    {
        try
        {
            var rows = self ? await documents.ListSelfAsync(ct) : await documents.ListAsync(employeeId, ct);
            return rows.Where(row => row.EmployeeId == employeeId && row.Status == "Active")
                .SelectMany(row => row.Versions.Select(version => new AttendanceEvidence(row.Id, version.Id, version.OriginalFileName)))
                .ToArray();
        }
        catch (Exception error) when (error is UnauthorizedAccessException or KeyNotFoundException) { return []; }
    }

    async Task<ScheduleChangeEvidence[]> IScheduleChangeEvidence.ListAsync(Guid employee, bool self, CancellationToken ct) =>
        (await ListAsync(employee, self, ct)).Select(file => new ScheduleChangeEvidence(file.DocumentId, file.VersionId, file.Name)).ToArray();
}
