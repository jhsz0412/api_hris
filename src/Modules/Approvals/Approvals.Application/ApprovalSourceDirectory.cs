using Approvals.Domain;

namespace Approvals.Application;

public sealed class ApprovalSourceDirectory(IApprovalWorkflowRepository workflows, IEnumerable<IApprovalSubmissionSource> sources,
    IEnumerable<IApprovalConsumerRegistration>? registrations = null)
{
    internal bool IsRegistered(string code) => registrations?.Any(registration => registration.ApplicationTypeCode == code) == true;

    internal async Task<ApprovalApplicationType> FindTypeAsync(string code, CancellationToken ct) =>
        await workflows.ApplicationTypeAsync(code.Trim().ToUpperInvariant(), ct)
            ?? throw new ArgumentException("Unknown approval application type.");

    internal async Task<ApprovalSourceRecord> AuthorizeAsync(ApprovalApplicationType type, ApprovalSourceCycle cycle,
        CancellationToken ct)
    {
        var adapters = sources.Where(source => source.ApplicationTypeCode == type.Code).ToArray();
        if (adapters.Length != 1)
            throw new InvalidOperationException("Exactly one source integration is required for this application type.");
        var source = await adapters[0].FindAuthorizedAsync(cycle.CompanyId, cycle.SourceRecordId, ct);
        if (source is null || source.CompanyId != cycle.CompanyId || source.SourceRecordId != cycle.SourceRecordId ||
            source.ApplicantEmployeeId != cycle.ApplicantEmployeeId)
            throw new UnauthorizedAccessException("The source application is unavailable for this applicant and company.");
        return source;
    }

    internal static void ValidateKeys(ApprovalSourceCycle cycle)
    {
        if (cycle.CompanyId == Guid.Empty || cycle.SourceRecordId == Guid.Empty || cycle.ApplicantEmployeeId == Guid.Empty ||
            cycle.SubmissionKey == Guid.Empty || cycle.CorrelationId == Guid.Empty || string.IsNullOrWhiteSpace(cycle.ApplicationTypeCode))
            throw new ArgumentException("Provide a company, application type, source record, applicant and submission key.");
    }
}
