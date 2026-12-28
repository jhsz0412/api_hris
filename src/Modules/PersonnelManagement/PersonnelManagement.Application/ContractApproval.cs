using Approvals.Application;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public interface IContractBackgroundCompany
{
    IDisposable Enter(Guid companyId);
}

public sealed class ContractApprovalAttempt
{
    public Guid? CompanyId { get; set; }
    public Guid? ContractId { get; set; }
    public Guid? SubmissionKey { get; set; }
}

public sealed class ContractApprovalSource(IEmploymentContractRepository contracts, IPersonnelAccess access,
    ContractApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public const string Code = "EMPLOYMENT_CONTRACT";
    public string ApplicationTypeCode => Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var row = await contracts.GetAsync(companyId, sourceRecordId, false, ct);
        if (row?.SubmissionKey is not Guid key) return null;
        if (attempt.CompanyId == companyId && attempt.ContractId == sourceRecordId && attempt.SubmissionKey == key &&
            row.Status == EmploymentContractStatus.PendingApproval)
            return new(companyId, sourceRecordId, row.EmployeeId, true, row.SubmittedByUserId, null);
        var actor = access.RequireCompany(PersonnelManagementPermissions.ContractsRead, false);
        if (actor.CompanyId != companyId) return null;
        return new(companyId, sourceRecordId, row.EmployeeId, false, actor.UserId, null);
    }
}

public sealed class ContractApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => ContractApprovalSource.Code;
}

public sealed class ContractSubmissionProcessor(IEmploymentContractRepository contracts, IApprovalConsumerService approvals,
    ContractApprovalAttempt attempt)
{
    public async Task ProcessAsync(Guid companyId, Guid contractId, CancellationToken ct)
    {
        var row = await contracts.GetAsync(companyId, contractId, false, ct);
        if (row?.Status != EmploymentContractStatus.PendingApproval || row.SubmissionKey is not Guid key) return;
        attempt.CompanyId = companyId;
        attempt.ContractId = contractId;
        attempt.SubmissionKey = key;
        try
        {
            var result = await approvals.SubmitAsync(new(companyId, ContractApprovalSource.Code, contractId,
                row.EmployeeId, key, key), ct);
            await contracts.WriteAsync(companyId, PersonnelWriteResources.Contracts, async () =>
            {
                var current = await contracts.GetAsync(companyId, contractId, true, ct);
                if (current?.Status == EmploymentContractStatus.PendingApproval && current.SubmissionKey == key)
                    current.RecordRequest(result.Request.RequestId);
                return true;
            }, ct);
        }
        catch (ApprovalSubmissionRejectedException)
        {
            await contracts.WriteAsync(companyId, PersonnelWriteResources.Contracts, async () =>
            {
                var current = await contracts.GetAsync(companyId, contractId, true, ct);
                if (current?.Status == EmploymentContractStatus.PendingApproval && current.SubmissionKey == key &&
                    current.ApprovalRequestId is null) current.RoutingFailed(key);
                return true;
            }, ct);
            throw;
        }
        finally { attempt.CompanyId = attempt.ContractId = attempt.SubmissionKey = null; }
    }
}

public sealed class ContractApprovalOutcomeHandler(IEmploymentContractRepository contracts) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => ContractApprovalSource.Code;

    public Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid contract approval outcome.");
        return contracts.WriteAsync(outcome.CompanyId, PersonnelWriteResources.Contracts, async () =>
        {
            var row = await contracts.GetAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            if (row is null || row.EmployeeId != outcome.ApplicantEmployeeId || row.SubmissionKey != outcome.SubmissionKey ||
                row.ApprovalRequestId is Guid request && request != outcome.RequestId)
                throw new InvalidOperationException("Approval outcome does not match the contract cycle.");
            var existing = await contracts.ReceiptAsync(outcome.CompanyId, outcome.EventId, ct);
            if (existing is not null)
            {
                if (existing.ContractId != row.Id || existing.SubmissionKey != outcome.SubmissionKey || existing.RequestId != outcome.RequestId)
                    throw new InvalidOperationException("Approval event ID belongs to another contract.");
                return false;
            }
            if (row.Status != EmploymentContractStatus.PendingApproval)
                throw new InvalidOperationException("Contract approval has already been decided.");
            row.RecordRequest(outcome.RequestId);
            row.ApplyApproval(outcome.Outcome switch
            {
                ApprovalOutcome.Approved => EmploymentContractStatus.Approved,
                ApprovalOutcome.Rejected => EmploymentContractStatus.Rejected,
                ApprovalOutcome.Cancelled => EmploymentContractStatus.Cancelled,
                _ => throw new ArgumentException("Unknown approval outcome.")
            });
            contracts.AddReceipt(new ContractApprovalReceipt { CompanyId = outcome.CompanyId, EventId = outcome.EventId,
                ContractId = row.Id, SubmissionKey = outcome.SubmissionKey, RequestId = outcome.RequestId });
            return true;
        }, ct);
    }
}
