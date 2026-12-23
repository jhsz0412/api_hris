using Organization.Application.DTOs;
using Organization.Domain.Entities;

namespace Organization.Application.Interfaces;

public interface IOrganizationRepository
{
    Task<List<Employee>> EmployeesAsync(bool includeArchived, CancellationToken ct);
    Task<Employee> GetAsync(Guid id, CancellationToken ct);
    Task<Guid?> SupervisorAsync(Guid id, CancellationToken ct);
    Task ValidateReferencesAsync(Employee employee, CancellationToken ct);
    Task<EmployeeResponse> WriteAsync(Func<Task<Employee>> change, CancellationToken ct);
    void Add(Employee employee);
    Task<List<DirectoryItem>> DepartmentsAsync(CancellationToken ct);
    Task<List<DirectoryItem>> PositionsAsync(CancellationToken ct);
    Task<List<DirectoryItem>> EmploymentTypesAsync(CancellationToken ct);
    Task<List<DirectoryItem>> EmploymentStatusesAsync(CancellationToken ct);
    Task<List<DirectoryItem>> WorkLocationsAsync(CancellationToken ct);
    Task<List<DirectoryItem>> SeparationReasonsAsync(CancellationToken ct);
    Task<DirectoryItem> SaveDepartmentAsync(Guid? id, DirectoryRequest request, CancellationToken ct);
    Task<DirectoryItem> SavePositionAsync(Guid? id, DirectoryRequest request, CancellationToken ct);
}
