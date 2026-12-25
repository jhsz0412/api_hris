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

    Task<List<DepartmentResponse>> DepartmentsAsync(CancellationToken ct);
    Task<DepartmentResponse> GetDepartmentAsync(Guid id, CancellationToken ct);
    Task<Department> GetDepartmentEntityAsync(Guid id, CancellationToken ct);
    Task<List<Department>> DepartmentHierarchyAsync(CancellationToken ct);
    Task<bool> DepartmentCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct);
    Task<bool> DepartmentNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct);
    Task<bool> IsEligibleDepartmentHeadAsync(Guid employeeId, CancellationToken ct);
    Task<DepartmentUsage> DepartmentUsageAsync(Guid departmentId, CancellationToken ct);
    Task<DepartmentResponse> WriteDepartmentAsync(Func<Task<Department>> change, CancellationToken ct);
    void AddDepartment(Department department);
    Task DeleteDepartmentAsync(Department department, CancellationToken ct);

    Task<List<DirectoryItem>> PositionsAsync(CancellationToken ct);
    Task<List<DirectoryItem>> EmploymentTypesAsync(CancellationToken ct);
    Task<List<DirectoryItem>> EmploymentStatusesAsync(CancellationToken ct);
    Task<List<DirectoryItem>> WorkLocationsAsync(CancellationToken ct);
    Task<List<DirectoryItem>> SeparationReasonsAsync(CancellationToken ct);
    Task<DirectoryItem> SavePositionAsync(Guid? id, DirectoryRequest request, CancellationToken ct);
}
