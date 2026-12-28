using Approvals.Application;
using PersonnelManagement.Domain;

namespace PersonnelManagement.Application;

public sealed class MovementApprovalAttempt
{
    public Guid? CompanyId { get; set; }
    public Guid? MovementId { get; set; }
    public Guid? SubmissionKey { get; set; }
}

public sealed class MovementApprovalSource(
    IEmployeeMovementRepository movements,
    IPersonnelAccess access,
    MovementApprovalAttempt attempt) : IApprovalSubmissionSource
{
    public const string Code = "EMPLOYEE_MOVEMENT";
    public string ApplicationTypeCode => Code;

    public async Task<ApprovalSourceRecord?> FindAuthorizedAsync(Guid companyId, Guid sourceRecordId, CancellationToken ct)
    {
        var row = await movements.GetAsync(companyId, sourceRecordId, false, ct);
        if (row?.SubmissionKey is not Guid key) return null;
        if (attempt.CompanyId == companyId && attempt.MovementId == sourceRecordId && attempt.SubmissionKey == key &&
            row.Status == EmployeeMovementStatus.PendingApproval)
            return new(companyId, sourceRecordId, row.EmployeeId, true, row.SubmittedByUserId, null);
        var actor = access.RequireCompany(PersonnelManagementPermissions.MovementsRead, false);
        if (actor.CompanyId != companyId) return null;
        return new(companyId, sourceRecordId, row.EmployeeId, false, actor.UserId, null);
    }
}

public sealed class MovementApprovalRegistration : IApprovalConsumerRegistration
{
    public string ApplicationTypeCode => MovementApprovalSource.Code;
}

public sealed class MovementSubmissionProcessor(
    IEmployeeMovementRepository movements,
    IApprovalConsumerService approvals,
    MovementApprovalAttempt attempt)
{
    public async Task ProcessAsync(Guid companyId, Guid movementId, CancellationToken ct)
    {
        var row = await movements.GetAsync(companyId, movementId, false, ct);
        if (row?.Status != EmployeeMovementStatus.PendingApproval || row.SubmissionKey is not Guid key) return;
        attempt.CompanyId = companyId;
        attempt.MovementId = movementId;
        attempt.SubmissionKey = key;
        try
        {
            var result = await approvals.SubmitAsync(new(companyId, MovementApprovalSource.Code, movementId,
                row.EmployeeId, key, key), ct);
            await movements.WriteAsync(companyId, PersonnelWriteResources.Movements, async () =>
            {
                var current = await movements.GetAsync(companyId, movementId, true, ct);
                if (current?.Status == EmployeeMovementStatus.PendingApproval && current.SubmissionKey == key)
                    current.RecordRequest(result.Request.RequestId);
                return true;
            }, ct);
        }
        catch (ApprovalSubmissionRejectedException)
        {
            await movements.WriteAsync(companyId, PersonnelWriteResources.Movements, async () =>
            {
                var current = await movements.GetAsync(companyId, movementId, true, ct);
                if (current?.Status == EmployeeMovementStatus.PendingApproval && current.SubmissionKey == key &&
                    current.ApprovalRequestId is null) current.RoutingFailed(key);
                return true;
            }, ct);
            throw;
        }
        finally { attempt.CompanyId = attempt.MovementId = attempt.SubmissionKey = null; }
    }
}

public sealed class MovementApprovalOutcomeHandler(
    IEmployeeMovementRepository movements,
    EmployeeMovementService service) : IApprovalOutcomeHandler
{
    public string ApplicationTypeCode => MovementApprovalSource.Code;

    public async Task ApplyAsync(ApprovalOutcomeV1 outcome, CancellationToken ct)
    {
        if (outcome.ApplicationTypeCode != ApplicationTypeCode || outcome.EventId == Guid.Empty || outcome.RequestId == Guid.Empty)
            throw new ArgumentException("Invalid movement approval outcome.");

        var today = await movements.TodayAsync(outcome.CompanyId, ct);
        var executeNow = await movements.WriteAsync(outcome.CompanyId, PersonnelWriteResources.Movements, async () =>
        {
            var row = await movements.GetAsync(outcome.CompanyId, outcome.SourceRecordId, true, ct);
            if (row is null || row.EmployeeId != outcome.ApplicantEmployeeId || row.SubmissionKey != outcome.SubmissionKey ||
                row.ApprovalRequestId is Guid request && request != outcome.RequestId)
                throw new InvalidOperationException("Approval outcome does not match the movement cycle.");
            var existing = await movements.ReceiptAsync(outcome.CompanyId, outcome.EventId, ct);
            if (existing is not null)
            {
                if (existing.MovementId != row.Id || existing.SubmissionKey != outcome.SubmissionKey || existing.RequestId != outcome.RequestId)
                    throw new InvalidOperationException("Approval event ID belongs to another movement.");
                return false;
            }
            if (row.Status != EmployeeMovementStatus.PendingApproval)
                throw new InvalidOperationException("Movement approval has already been decided.");

            row.RecordRequest(outcome.RequestId);
            row.ApplyApproval(outcome.Outcome switch
            {
                ApprovalOutcome.Approved => EmployeeMovementStatus.Approved,
                ApprovalOutcome.Rejected => EmployeeMovementStatus.Rejected,
                ApprovalOutcome.Cancelled => EmployeeMovementStatus.Cancelled,
                _ => throw new ArgumentException("Unknown approval outcome.")
            }, today);
            movements.AddReceipt(new MovementApprovalReceipt
            {
                CompanyId = outcome.CompanyId,
                EventId = outcome.EventId,
                MovementId = row.Id,
                SubmissionKey = outcome.SubmissionKey,
                RequestId = outcome.RequestId
            });
            return row.Status == EmployeeMovementStatus.Approved && row.EffectiveDate <= today;
        }, ct);

        if (executeNow)
            await service.ExecuteMovementAsync(outcome.CompanyId, outcome.SourceRecordId, ct);
    }
}
