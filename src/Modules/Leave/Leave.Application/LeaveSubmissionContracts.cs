using Leave.Domain;

namespace Leave.Application;

public static class LeaveApproval
{
    public const string Code = "LEAVE";
}

public interface ILeaveSubmissionStore
{
    Task<LeaveSubmissionIntent?> FindAsync(Guid companyId, Guid key, bool track, CancellationToken ct);
    Task<LeaveSubmissionIntent?> FindActiveAsync(Guid companyId, Guid applicationId, CancellationToken ct);
    Task<bool> HasReceiptAsync(Guid companyId, Guid eventId, CancellationToken ct);
    void Add(LeaveSubmissionIntent intent);
    void Add(LeaveApprovalReceipt receipt);
}

// Scoped to one processing attempt. The source adapter verifies the persisted lease before routing.
public sealed class LeaveApprovalAttempt
{
    public Guid? CompanyId { get; set; }
    public Guid? ApplicationId { get; set; }
    public Guid? SubmissionKey { get; set; }
    public Guid? LeaseToken { get; set; }
    internal bool ApplicantCancellation { get; set; }
    internal bool AdministrationRead { get; set; }
}

public interface ILeaveRecoveryCompany
{
    void Select(Guid companyId);
}

public sealed record LeaveApprovalProgress(Guid RequestId, string Status, string DeliveryStatus,
    LeaveApprovalLevel[] Levels);

public sealed record LeaveApprovalLevel(int Number, string Name, string Status, int ApprovedTasks, int TotalTasks);
