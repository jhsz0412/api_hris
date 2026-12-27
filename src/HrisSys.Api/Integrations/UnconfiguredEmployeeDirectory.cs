using Identity.Application.Interfaces;

namespace HrisSys.Api.Integrations;

internal sealed class UnconfiguredEmployeeDirectory : IEmployeeDirectory
{
    public Task<bool> DepartmentExistsAsync(Guid id, CancellationToken ct) => Task.FromResult(false);
    public Task<Guid[]> MatchingEmployeesAsync(Guid[] own, Guid[] managers, Guid[] departments, CancellationToken ct) =>
        Task.FromResult(Array.Empty<Guid>());
    public Task<EmployeeAccess?> ResolveAsync(Guid employeeId, CancellationToken ct) => Task.FromResult<EmployeeAccess?>(null);
}
