namespace Identity.Application.Interfaces;

public sealed record EmployeeAccess(Guid DepartmentId, Guid AccessStamp);

public interface IEmployeeDirectory
{
    Task<bool> DepartmentExistsAsync(Guid id, CancellationToken ct);
    Task<Guid[]> MatchingEmployeesAsync(Guid? own, Guid? manager, Guid[] departments, CancellationToken ct);
    Task<EmployeeAccess?> ResolveAsync(Guid employeeId, CancellationToken ct);
}
