namespace Identity.Application.Interfaces;

public sealed record EmployeeAccess(Guid DepartmentId, Guid AccessStamp);

public interface IEmployeeDirectory
{
    Task<bool> DepartmentExistsAsync(Guid id, CancellationToken ct);
    Task<Guid[]> MatchingEmployeesAsync(Guid[] own, Guid[] managers, Guid[] departments, CancellationToken ct);
    Task<EmployeeAccess?> ResolveAsync(Guid employeeId, CancellationToken ct);
    Task<EmployeeAccess?> ResolveAuthenticationAsync(Guid employeeId, CancellationToken ct) => ResolveAsync(employeeId, ct);
    Task<EmployeeAccess?> ResolveUserAuthenticationAsync(Guid userId, Guid employeeId, CancellationToken ct) => ResolveAuthenticationAsync(employeeId, ct);
}
