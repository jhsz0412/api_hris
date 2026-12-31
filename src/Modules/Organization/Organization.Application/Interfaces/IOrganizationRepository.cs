using Organization.Application.DTOs;
using Organization.Domain.Entities;

namespace Organization.Application.Interfaces;

public interface IOrganizationRepository
{
    Task<List<Employee>> EmployeesAsync(bool includeArchived, CancellationToken ct);
    Task<Dictionary<Guid, string>> EmploymentTypeNamesAsync(CancellationToken ct);
    Task<Dictionary<Guid, string>> EmploymentStatusNamesAsync(CancellationToken ct);
    Task<List<EmployeeResponse>> EmployeesReadAsync(bool includeArchived, bool privateAccess,
        EmployeeReadScope scope, EmployeeReadScope privateScope, CancellationToken ct);
    Task<EmployeePageResponse> EmployeeDirectoryAsync(EmployeeDirectoryQuery query, bool privateAccess,
        EmployeeReadScope scope, EmployeeReadScope privateScope, CancellationToken ct);
    Task<EmployeeResponse?> GetEmployeeReadAsync(Guid id, bool privateAccess,
        EmployeeReadScope scope, CancellationToken ct);
    Task<List<EmployeeAssignmentResponse>?> EmployeeAssignmentsReadAsync(Guid employeeId,
        EmployeeReadScope scope, CancellationToken ct);
    Task<List<EmployeeEmploymentHistoryResponse>?> EmployeeEmploymentHistoryReadAsync(Guid employeeId,
        EmployeeReadScope scope, CancellationToken ct);
    Task<EmployeeAssignment?> CurrentAssignmentAsync(Guid employeeId, CancellationToken ct);
    Task<DateOnly?> LatestEmploymentStatusEffectiveDateAsync(Guid employeeId, CancellationToken ct);
    void AddEmployeeAssignment(EmployeeAssignment assignment);
    void AddEmployeeEmploymentHistory(EmployeeEmploymentHistory history);
    Guid ResolveWriteCompanyId();
    Task<bool> EmployeeNumberExistsAsync(string normalizedEmployeeNumber, Guid? exceptId, CancellationToken ct);
    Task<bool> EmployeeBiometricsIdExistsAsync(Guid companyId, string biometricsId, Guid? exceptEmployeeId,
        CancellationToken ct);
    Task<bool> BiometricIdAssignedToOtherEmployeeAsync(Guid companyId, string biometricsId, Guid employeeId,
        CancellationToken ct);
    Task<bool> BiometricIdAssignedToEmployeeAsync(Guid companyId, string biometricsId, Guid employeeId,
        CancellationToken ct);
    void AddEmployeeBiometricIdAssignment(EmployeeBiometricIdAssignment assignment);
    Task<Employee> GetAsync(Guid id, CancellationToken ct);
    Task<Employee> GetScopedAsync(Guid id, EmployeeReadScope scope, CancellationToken ct);
    Task<Guid?> SupervisorAsync(Guid id, CancellationToken ct);
    Task ValidateReferencesAsync(Employee employee, Guid? originalDepartmentId, Guid? originalPositionId,
        Guid? originalEmploymentTypeId, Guid? originalEmploymentStatusId, CancellationToken ct);
    Task<EmployeeResponse> WriteAsync(Func<Task<Employee>> change, CancellationToken ct);
    void Add(Employee employee);

    Task<EmployeeProfileResponse?> EmployeeProfileReadAsync(Guid employeeId, bool includeIdentifiers,
        EmployeeReadScope scope, CancellationToken ct);
    Task<EmployeeCompletenessResponse?> EmployeeCompletenessReadAsync(Guid employeeId,
        EmployeeReadScope readScope, EmployeeReadScope privateScope, EmployeeReadScope documentsScope,
        EmployeeReadScope historyScope, CancellationToken ct);
    Task<bool> IsInScopeAsync(Guid employeeId, EmployeeReadScope scope, CancellationToken ct);
    Task<DateOnly> BusinessDateAsync(Guid employeeId, EmployeeReadScope scope, CancellationToken ct);
    Task RecordAccessAuditAsync(string entity, string recordKey, string action, string? fields, CancellationToken ct);
    Task<EmployeePersonalInformation?> GetPersonalInformationAsync(Guid employeeId, CancellationToken ct);
    Task<EmployeeContactInformation?> GetContactInformationAsync(Guid employeeId, CancellationToken ct);
    Task<EmployeeAddress?> GetEmployeeAddressAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeEmergencyContact?> GetEmployeeEmergencyContactAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeFamilyMember?> GetEmployeeFamilyMemberAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeGovernmentIdentification?> GetEmployeeGovernmentIdentificationAsync(Guid employeeId, Guid id,
        CancellationToken ct);
    Task<bool> EmployeeAddressTypeExistsAsync(Guid employeeId, string addressType, Guid? exceptId, CancellationToken ct);
    Task<bool> EmployeeSpouseExistsAsync(Guid employeeId, Guid? exceptId, CancellationToken ct);
    Task<bool> EmployeeGovernmentIdentificationExistsAsync(Guid employeeId, string idType, string number,
        Guid? exceptId, CancellationToken ct);
    Task<EmployeeEducation?> GetEmployeeEducationAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeWorkExperience?> GetEmployeeWorkExperienceAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeEligibility?> GetEmployeeEligibilityAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeLicense?> GetEmployeeLicenseAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeTraining?> GetEmployeeTrainingAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeSkill?> GetEmployeeSkillAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<EmployeeReference?> GetEmployeeReferenceAsync(Guid employeeId, Guid id, CancellationToken ct);
    Task<bool> EmployeeLicenseNumberExistsAsync(Guid employeeId, string licenseNumber, Guid? exceptId,
        CancellationToken ct);
    Task<bool> EmployeeSkillNameExistsAsync(Guid employeeId, string skillName, Guid? exceptId, CancellationToken ct);
    void AddPersonalInformation(EmployeePersonalInformation information);
    void AddContactInformation(EmployeeContactInformation information);
    void AddEmployeeAddress(EmployeeAddress address);
    void AddEmployeeEmergencyContact(EmployeeEmergencyContact contact);
    void AddEmployeeFamilyMember(EmployeeFamilyMember member);
    void AddEmployeeGovernmentIdentification(EmployeeGovernmentIdentification identification);
    void AddEmployeeEducation(EmployeeEducation education);
    void AddEmployeeWorkExperience(EmployeeWorkExperience experience);
    void AddEmployeeEligibility(EmployeeEligibility eligibility);
    void AddEmployeeLicense(EmployeeLicense license);
    void AddEmployeeTraining(EmployeeTraining training);
    void AddEmployeeSkill(EmployeeSkill skill);
    void AddEmployeeReference(EmployeeReference reference);
    void RemoveEmployeeAddress(EmployeeAddress address);
    void RemoveEmployeeEmergencyContact(EmployeeEmergencyContact contact);
    void RemoveEmployeeFamilyMember(EmployeeFamilyMember member);
    void RemoveEmployeeGovernmentIdentification(EmployeeGovernmentIdentification identification);
    void RemoveEmployeeEducation(EmployeeEducation education);
    void RemoveEmployeeWorkExperience(EmployeeWorkExperience experience);
    void RemoveEmployeeEligibility(EmployeeEligibility eligibility);
    void RemoveEmployeeLicense(EmployeeLicense license);
    void RemoveEmployeeTraining(EmployeeTraining training);
    void RemoveEmployeeSkill(EmployeeSkill skill);
    void RemoveEmployeeReference(EmployeeReference reference);
    Task<EmployeeProfileResponse> WriteProfileAsync(Func<Task<Employee>> change, bool includeIdentifiers,
        CancellationToken ct);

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

    Task<List<EmploymentTypeResponse>> EmploymentTypesListAsync(CancellationToken ct);
    Task<EmploymentTypeResponse> GetEmploymentTypeAsync(Guid id, CancellationToken ct);
    Task<EmploymentType> GetEmploymentTypeEntityAsync(Guid id, CancellationToken ct);
    Task<bool> EmploymentTypeCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct);
    Task<bool> EmploymentTypeNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct);
    Task<bool> EmploymentTypeReferencedAsync(Guid id, CancellationToken ct);
    Task<int> EmploymentTypeActiveEmployeeCountAsync(Guid id, CancellationToken ct);
    Task<EmploymentTypeResponse> WriteEmploymentTypeAsync(Func<Task<EmploymentType>> change, CancellationToken ct);
    void AddEmploymentType(EmploymentType employmentType);
    Task DeleteEmploymentTypeAsync(EmploymentType employmentType, CancellationToken ct);

    Task<List<EmploymentStatusResponse>> EmploymentStatusesListAsync(CancellationToken ct);
    Task<EmploymentStatusResponse> GetEmploymentStatusAsync(Guid id, CancellationToken ct);
    Task<EmploymentStatus> GetEmploymentStatusEntityAsync(Guid id, CancellationToken ct);
    Task<bool> EmploymentStatusCodeExistsAsync(string normalizedCode, Guid? exceptId, CancellationToken ct);
    Task<bool> EmploymentStatusNameExistsAsync(string normalizedName, Guid? exceptId, CancellationToken ct);
    Task<bool> EmploymentStatusReferencedAsync(Guid id, CancellationToken ct);
    Task<int> EmploymentStatusActiveEmployeeCountAsync(Guid id, CancellationToken ct);
    Task<HashSet<Guid>> EmploymentStatusIdsAsync(CancellationToken ct);
    Task SyncEmploymentStatusTransitionsAsync(Guid fromStatusId, IReadOnlyCollection<Guid> toStatusIds, CancellationToken ct);
    Task<EmploymentStatusResponse> WriteEmploymentStatusAsync(Func<Task<EmploymentStatus>> change, CancellationToken ct);
    void AddEmploymentStatus(EmploymentStatus employmentStatus);
    Task DeleteEmploymentStatusAsync(EmploymentStatus employmentStatus, CancellationToken ct);

    Task<List<DirectoryItem>> WorkLocationsAsync(CancellationToken ct);
    Task<List<DirectoryItem>> WorkLocationsAsync(Guid companyId, CancellationToken ct);
    Task<List<DirectoryItem>> SeparationReasonsAsync(CancellationToken ct);
}
