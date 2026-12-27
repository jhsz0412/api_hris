namespace Approvals.Domain;

public enum ApprovalMode { Sequential = 1, Parallel }
public enum ApprovalCoverageMode { Employees = 1, Departments, AllEmployees }
public enum ApprovalCompletionRule { AnyOne = 1, AllRequired }
public enum ApprovalRequestStatus { Pending = 1, Approved, Rejected, Cancelled }
public enum ApprovalLevelStatus { Waiting = 1, Active, Approved, Rejected, Closed }
public enum ApprovalTaskStatus { Waiting = 1, Pending, Approved, Rejected, Closed }
public enum ApprovalDecision { Approve = 1, Reject }
public enum ApprovalEventType
{
    WorkflowCreated = 1, WorkflowDeactivated, RequestSubmitted, TaskApproved, TaskRejected,
    RequestApproved, RequestRejected, WorkflowRevised, WorkflowActivated, WorkflowArchived,
    RequestCancelled, LevelActivated, LevelApproved, LevelRejected, LevelClosed
}

public interface ICompanyApprovalRecord
{
    Guid CompanyId { get; }
}

// Submission facts come from the owning employment directory for the company business date.
public sealed record ApprovalEmployment(Guid CompanyId, Guid EmployeeId, Guid PersonId, Guid? DepartmentId, bool IsEligible);

internal static class ApprovalRules
{
    internal static Guid Id(Guid value, string name) =>
        value != Guid.Empty ? value : throw new ArgumentException("An identifier is required.", name);

    internal static string Text(string value, int limit, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > limit)
            throw new ArgumentException($"A value of up to {limit} characters is required.", name);
        return value.Trim();
    }

    internal static DateTime Utc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : throw new ArgumentException("Use a UTC event timestamp.");

    internal static void Defined<T>(T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
    }
}
