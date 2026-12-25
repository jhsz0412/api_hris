using Organization.Application.DTOs;
using Organization.Domain.Entities;

namespace Organization.Application.Interfaces;

public interface IOrganizationRepository
{
    Task<List<Employee>> EmployeesAsync(bool includeArchived, CancellationToken ct);
    Task<Employee> GetAsync(Guid id, CancellationToken ct);
    Task<Guid?> SupervisorAsync(Guid id, CancellationToken ct);
    Task ValidateReferencesAsync(Employee employee, Guid? originalDepartmentId, Guid? originalPositionId, CancellationToken ct);
    Task<EmployeeResponse> WriteAsync(Func<Task<Employee>> change, CancellationToken ct);
    void Add(Employee employee);

    Task<List<DepartmentResponse>> DepartmentsAsync(CancellationToken ct);
    Task<DepartmentResponse> GetDepartmentAsync(Guid id, CancellationToken ct);
    Task<Department> GetDepartmentEntityAsync(Guid id, CancellationToken ct);
    Task<Department?> FindDepartmentAsync(Guid id, CancellationToken ct);
    Task<List<Department>> DepartmentHierarchyAsync(CancellationToken ct);
    Task<bool> DepartmentCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct);
    Task<bool> DepartmentNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct);
    Task<bool> IsEligibleDepartmentHeadAsync(Guid employeeId, CancellationToken ct);
    Task<DepartmentUsage> DepartmentUsageAsync(Guid departmentId, CancellationToken ct);
    Task<DepartmentResponse> WriteDepartmentAsync(Func<Task<Department>> change, CancellationToken ct);
    void AddDepartment(Department department);
    Task DeleteDepartmentAsync(Department department, CancellationToken ct);

    Task<List<PositionResponse>> PositionsListAsync(CancellationToken ct);
    Task<PositionResponse> GetPositionAsync(Guid id, CancellationToken ct);
    Task<Position> GetPositionEntityAsync(Guid id, CancellationToken ct);
    Task<Position?> FindPositionAsync(Guid id, CancellationToken ct);
    Task<bool> PositionCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct);
    Task<bool> PositionTitleExistsAsync(string normalizedTitle, Guid? exceptId, CancellationToken ct);
    Task<PositionUsage> PositionUsageAsync(Guid positionId, CancellationToken ct);
    Task<PositionResponse> WritePositionAsync(Func<Task<Position>> change, CancellationToken ct);
    void AddPosition(Position position);
    Task DeletePositionAsync(Position position, CancellationToken ct);

    Task<List<DepartmentPositionResponse>> DepartmentPositionsAsync(Guid? departmentId, Guid? positionId, CancellationToken ct);
    Task<DepartmentPositionResponse> GetDepartmentPositionAsync(Guid id, CancellationToken ct);
    Task<DepartmentPosition> GetDepartmentPositionEntityAsync(Guid id, CancellationToken ct);
    Task<bool> DepartmentPositionExistsAsync(Guid departmentId, Guid positionId, Guid? exceptId, CancellationToken ct);
    Task<DepartmentPositionUsage> DepartmentPositionUsageAsync(Guid departmentId, Guid positionId, CancellationToken ct);
    Task<DepartmentPositionResponse> WriteDepartmentPositionAsync(Func<Task<DepartmentPosition>> change, CancellationToken ct);
    void AddDepartmentPosition(DepartmentPosition assignment);
    Task DeleteDepartmentPositionAsync(DepartmentPosition assignment, CancellationToken ct);

    Task<List<DirectoryItem>> EmploymentTypesAsync(CancellationToken ct);
    Task<List<DirectoryItem>> EmploymentStatusesAsync(CancellationToken ct);
    Task<List<DirectoryItem>> WorkLocationsAsync(CancellationToken ct);
    Task<List<DirectoryItem>> SeparationReasonsAsync(CancellationToken ct);
}
