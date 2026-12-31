using Approvals.Application;
using Organization.Application.Interfaces;
using Timekeeping.Domain;

namespace Timekeeping.Application;

public interface IAttendanceBackgroundCompany
{
    IDisposable Enter(Guid company);
}

public sealed class AttendanceApprovalAttempt
{
    internal Guid? Company { get; set; }
    internal Guid? Application { get; set; }
    internal Guid? Key { get; set; }
    internal Guid? Lease { get; set; }
    internal string? ReadPermission { get; set; }
    internal string? CancellationPermission { get; set; }
}

public sealed class AttendanceApproval(IAttendanceApplicationStore store, IAttendanceApplicationAccess access,
    ITimekeepingOrganizationDirectory organization, IEmployeeReadScopeResolver scopes, AttendanceApprovalAttempt attempt,
    string applicationTypeCode = AttendanceApproval.Code)
    : IApprovalSubmissionSource
{
    public const string Code = "ATTENDANCE_APPLICATION";
    public const string OfficialBusinessCode = "OFFICIAL_BUSINESS";
    public string ApplicationTypeCode => applicationTypeCode;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var row = await store.FindAsync(companyId, sourceRecordId, false, ct);
        if (row?.SubmissionKey is not Guid key || CodeFor(row.Type) != applicationTypeCode) return null;
        if (attempt.Lease.HasValue)
        {
            if (attempt.Company != companyId || attempt.Application != sourceRecordId || attempt.Key != key ||
                attempt.Lease != row.LeaseToken || row.Status != AttendanceApplicationStatus.Submitted) return null;
            return new(companyId, row.Id, row.EmployeeId, true, row.SubmittedByUserId, row.SubmittedByEmployeeId,
                RequireIndependentApproval: true);
        }
        var permission = attempt.CancellationPermission ?? attempt.ReadPermission;
        if (permission is null) return null;
        var actor = access.Require(permission, attempt.CancellationPermission is not null);
        if (actor.CompanyId != companyId) return null;
        var visible = permission == AttendanceApplicationPermissions.Mine ? actor.EmployeeId == row.EmployeeId :
            (await organization.VisibleEmployeeIdsAsync(companyId, scopes.Resolve(permission), ct)).Contains(row.EmployeeId);
        return visible ? new(companyId, row.Id, row.EmployeeId, false, actor.UserId, actor.EmployeeId,
            CanCancel: attempt.CancellationPermission is not null && row.CancellationTarget.HasValue) : null;
    }

    internal static ApprovalSourceCycle Cycle(AttendanceApplication row) =>
        new(row.CompanyId, CodeFor(row.Type), row.Id, row.EmployeeId, row.SubmissionKey!.Value, row.SubmissionKey);

    internal static string CodeFor(AttendanceApplicationType type) =>
        type == AttendanceApplicationType.OfficialBusiness ? OfficialBusinessCode : Code;
}

public sealed class AttendanceApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => AttendanceApproval.Code;
}

public sealed class OfficialBusinessApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => AttendanceApproval.OfficialBusinessCode;
}

public sealed class AttendanceApprovalProcessor(IAttendanceApplicationStore store, IApprovalConsumerService approvals,
    AttendanceApprovalAttempt attempt, TimeProvider clock)
{
    public async Task ProcessAsync(Guid company, Guid id, CancellationToken ct)
    {
        var claimed = await store.WriteAsync(company, async () =>
        {
            var row = await store.FindAsync(company, id, true, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            if (row is null || row.Status != AttendanceApplicationStatus.Submitted || row.RetryAtUtc is null ||
                row.RetryAtUtc > now || row.SubmissionKey is null) return null;
            row.Claim(now);
            return row;
        }, ct);
        if (claimed?.SubmissionKey is not Guid key) return;
        attempt.Company = company;
        attempt.Application = id;
        attempt.Key = key;
        attempt.Lease = claimed.LeaseToken;
        ApprovalSubmissionResult? receipt = null;
        string? failure = null;
        try
        {
            receipt = await approvals.SubmitAsync(new(company, AttendanceApproval.CodeFor(claimed.Type), id, claimed.EmployeeId, key, key), ct);
        }
        catch (ApprovalSubmissionRejectedException error) { failure = error.Message[..Math.Min(500, error.Message.Length)]; }
        finally { attempt.Lease = null; }
        await store.WriteAsync(company, async () =>
        {
            var row = await store.FindAsync(company, id, true, ct);
            if (row is null || row.SubmissionKey != key || row.LeaseToken != claimed.LeaseToken ||
                row.Status != AttendanceApplicationStatus.Submitted) return false;
            if (receipt is not null) row.RecordRequest(receipt.Request.RequestId);
            else if (failure is not null) row.RoutingFailed(failure);
            store.Add(new AttendanceApplicationEvent(company, id, row.Version,
                receipt is not null ? "Approval started" : "Routing failed", row.Status, clock.GetUtcNow().UtcDateTime, null));
            return true;
        }, ct);
    }
}

public sealed class AttendanceApprovalOutcome(IAttendanceApplicationStore store, string applicationTypeCode = AttendanceApproval.Code) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => applicationTypeCode;

    public Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid attendance approval outcome.");
        return store.WriteAsync(outcome.CompanyId, async () =>
        {
            var prior = await store.ReceiptAsync(outcome.CompanyId, outcome.EventId, ct);
            if (prior is not null)
            {
                if (prior.ApplicationId != outcome.SourceRecordId || prior.RequestId != outcome.RequestId || prior.SubmissionKey != outcome.SubmissionKey)
                    throw new InvalidOperationException("The approval event belongs to another application.");
                return false;
            }
            var row = await store.FindAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            if (row is null || row.EmployeeId != outcome.ApplicantEmployeeId || AttendanceApproval.CodeFor(row.Type) != applicationTypeCode)
                throw new InvalidOperationException("The outcome has no matching attendance application.");
            if (row.SubmissionKey != outcome.SubmissionKey) return false;
            var status = outcome.Outcome switch
            {
                ApprovalOutcome.Approved => AttendanceApplicationStatus.Approved,
                ApprovalOutcome.Rejected => AttendanceApplicationStatus.Rejected,
                ApprovalOutcome.Cancelled => AttendanceApplicationStatus.Cancelled,
                _ => throw new ArgumentException("Unknown approval outcome.")
            };
            row.Complete(status, outcome.RequestId);
            if (status == AttendanceApplicationStatus.Approved)
                store.Add(new AttendanceAuthorization(row.CompanyId, row.Id, row.EmployeeId, row.Type, row.From, row.To,
                    outcome.RequestId, outcome.OccurredAtUtc,
                    row.SubmittedSnapshotJson ?? throw new InvalidOperationException("The approved application has no submitted snapshot.")));
            store.Add(new AttendanceApprovalReceipt(row.CompanyId, outcome.EventId, row.Id, outcome.SubmissionKey, outcome.RequestId));
            store.Add(new AttendanceApplicationEvent(row.CompanyId, row.Id, row.Version, row.Status.ToString(),
                row.Status, outcome.OccurredAtUtc, null));
            return true;
        }, ct);
    }
}
