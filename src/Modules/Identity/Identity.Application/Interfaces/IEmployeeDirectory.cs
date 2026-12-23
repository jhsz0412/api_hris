namespace Identity.Application.Interfaces;

public sealed record EmployeeAccess(Guid DepartmentId, Guid AccessStamp);

public interface IEmployeeDirectory
{
    Task<EmployeeAccess?> ResolveAsync(Guid employeeId, CancellationToken ct);
}
