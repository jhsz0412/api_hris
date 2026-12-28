using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class EmployeeService(
    IOrganizationRepository repository,
    IEmployeeReadScopeResolver? scopeResolver = null)
{
    private const string InitialAssignmentReason = "Initial employment assignment.";
    private const string InitialStatusReason = "Initial employment status.";
    private const string UpdatedRecordReason = "Updated through the employee record.";

    private EmployeeReadScope ReadScope(string permission = "employees.read") =>
        scopeResolver?.Resolve(permission) ?? EmployeeReadScope.Global;
    private static DateOnly Today() => DateOnly.FromDateTime(DateTime.UtcNow);

    public Task<IEnumerable<EmployeeResponse>> ListAsync(bool includeArchived, bool privateAccess, CancellationToken ct) =>
        ListCoreAsync(includeArchived, privateAccess, ct);

    private async Task<IEnumerable<EmployeeResponse>> ListCoreAsync(bool includeArchived, bool privateAccess,
        CancellationToken ct) =>
        await repository.EmployeesReadAsync(includeArchived, privateAccess, ReadScope(),
            ReadScope("employees.private"), ct);

    public Task<EmployeePageResponse> DirectoryAsync(EmployeeDirectoryQuery query, bool privateAccess, CancellationToken ct)
    {
        query.Validate();
        return repository.EmployeeDirectoryAsync(query, privateAccess, ReadScope(),
            ReadScope("employees.private"), ct);
    }

    public async Task<EmployeeResponse> GetAsync(Guid id, bool privateAccess, CancellationToken ct)
    {
        var scopedPrivate = privateAccess && await repository.IsInScopeAsync(id, ReadScope("employees.private"), ct);
        return await repository.GetEmployeeReadAsync(id, scopedPrivate, ReadScope("employees.read"), ct)
            ?? throw new KeyNotFoundException();
    }

    public async Task<EmployeeCompletenessResponse> GetCompletenessAsync(Guid id, bool privateAccess,
        CancellationToken ct)
    {
        var privateScope = privateAccess ? ReadScope("employees.private") : EmployeeReadScope.None;
        return await repository.EmployeeCompletenessReadAsync(
            id,
            ReadScope("employees.read"),
            privateScope,
            ReadScope("employees.documents.read"),
            ReadScope("employees.history.read"),
            ct) ?? throw new KeyNotFoundException();
    }

    public async Task<List<EmployeeAssignmentResponse>> AssignmentsAsync(Guid employeeId, CancellationToken ct)
    {
        if (!await repository.IsInScopeAsync(employeeId, ReadScope("employees.read"), ct))
            throw new KeyNotFoundException();
        var result = await repository.EmployeeAssignmentsReadAsync(employeeId, ReadScope("employees.history.read"), ct)
            ?? throw new KeyNotFoundException();
        await repository.RecordAccessAuditAsync("EmployeeAssignmentHistory", employeeId.ToString(), "Accessed", null, ct);
        return result;
    }

    public async Task<List<EmployeeEmploymentHistoryResponse>> EmploymentHistoryAsync(Guid employeeId,
        CancellationToken ct)
    {
        if (!await repository.IsInScopeAsync(employeeId, ReadScope("employees.read"), ct))
            throw new KeyNotFoundException();
        var result = await repository.EmployeeEmploymentHistoryReadAsync(employeeId, ReadScope("employees.history.read"), ct)
            ?? throw new KeyNotFoundException();
        await repository.RecordAccessAuditAsync("EmployeeEmploymentHistory", employeeId.ToString(), "Accessed", null, ct);
        return result;
    }

    public Task<EmployeeResponse> SaveAsync(Guid? id, EmployeeRequest request, CancellationToken ct) =>
        SaveAsync(id, request, null, ct);

    public Task<EmployeeResponse> SaveAsync(Guid? id, EmployeeRequest request, Guid? actor, CancellationToken ct) =>
        repository.WriteAsync(async () =>
        {
            var employee = id.HasValue ? await repository.GetAsync(id.Value, ct) : new Employee();
            if (id.HasValue) await EnsurePrivateScopeAsync(id.Value, ct);
            var companyId = id.HasValue ? employee.CompanyId : repository.ResolveWriteCompanyId();
            Guid? originalDepartmentId = null;
            Guid? originalPositionId = null;
            Guid? originalEmploymentTypeId = null;
            Guid? originalEmploymentStatusId = null;
            Guid? originalSupervisorId = null;
            var assignmentChanged = false;
            var statusChanged = false;
            if (id.HasValue)
            {
                CheckVersion(employee, request.RowVersion);
                originalDepartmentId = employee.DepartmentId;
                originalPositionId = employee.PositionId;
                originalEmploymentTypeId = employee.EmploymentTypeId;
                originalEmploymentStatusId = employee.EmploymentStatusId;
                originalSupervisorId = employee.ReportsToEmployeeId;
            }
            var candidateNumber = request.EmployeeNumber?.Trim();
            if (!string.IsNullOrWhiteSpace(candidateNumber) &&
                await repository.EmployeeNumberExistsAsync(candidateNumber.ToUpperInvariant(), id, ct))
                throw new InvalidOperationException("An employee with this employee number already exists.");
            if (id.HasValue)
            {
                // Validate a detached copy first so failed requests never leave the
                // tracked employee entity partially mutated.
                var candidate = CloneForValidation(employee);
                request.Apply(candidate);
                await ValidateBiometricsIdAsync(companyId, candidate.Id, candidate.BiometricsId, ct);
                assignmentChanged = originalDepartmentId != candidate.DepartmentId ||
                    originalPositionId != candidate.PositionId ||
                    originalSupervisorId != candidate.ReportsToEmployeeId ||
                    originalEmploymentTypeId != candidate.EmploymentTypeId;
                statusChanged = originalEmploymentStatusId != candidate.EmploymentStatusId;
                await repository.ValidateReferencesAsync(candidate, originalDepartmentId, originalPositionId,
                    originalEmploymentTypeId, originalEmploymentStatusId, ct);
                await ValidateSupervisorChainAsync(candidate.Id, candidate.ReportsToEmployeeId, ct);
                if (assignmentChanged)
                {
                    var today = Today();
                    if (today < candidate.CurrentEmploymentStartDate)
                        throw new ArgumentException("An assignment change cannot precede the current employment start date.");
                    if (await repository.CurrentAssignmentAsync(employee.Id, ct) is { } current &&
                        today <= current.EffectiveFrom)
                        throw new ArgumentException("A new assignment must start after the current assignment start date.");
                }
                request.Apply(employee);
                // Phase 7 personal information is authoritative once the profile record exists;
                // legacy master columns remain a compatibility mirror for existing consumers.
                var personal = await repository.GetPersonalInformationAsync(employee.Id, ct);
                if (personal is not null)
                {
                    employee.DateOfBirth = personal.BirthDate;
                    employee.SexCode = personal.SexCode;
                    employee.CivilStatusCode = personal.CivilStatusCode;
                    employee.NationalityCode = personal.Citizenship;
                }
            }
            else
            {
                employee.CompanyId = companyId;
                request.Apply(employee);
                await ValidateBiometricsIdAsync(companyId, employee.Id, employee.BiometricsId, ct);
                await repository.ValidateReferencesAsync(employee, originalDepartmentId, originalPositionId,
                    originalEmploymentTypeId, originalEmploymentStatusId, ct);
                await ValidateSupervisorChainAsync(employee.Id, employee.ReportsToEmployeeId, ct);
            }

            if (!id.HasValue)
            {
                repository.Add(employee);
                repository.AddEmployeeAssignment(BuildAssignment(employee, employee.CurrentEmploymentStartDate,
                    InitialAssignmentReason, actor, null));
                repository.AddEmployeeEmploymentHistory(BuildHistory(employee.Id, null, employee.EmploymentStatusId,
                    employee.CurrentEmploymentStartDate, InitialStatusReason, actor, null));
            }
            else
            {
                var today = Today();
                if (assignmentChanged)
                {
                    var current = await repository.CurrentAssignmentAsync(employee.Id, ct);
                    if (current is null)
                    {
                        repository.AddEmployeeAssignment(BuildAssignment(employee, employee.CurrentEmploymentStartDate,
                            UpdatedRecordReason, actor, null));
                    }
                    else if (today > current.EffectiveFrom)
                    {
                        current.Close(today.AddDays(-1));
                        repository.AddEmployeeAssignment(BuildAssignment(employee, today,
                            UpdatedRecordReason, actor, null));
                    }
                }
                if (statusChanged)
                {
                    var effectiveDate = today < employee.CurrentEmploymentStartDate
                        ? employee.CurrentEmploymentStartDate : today;
                    repository.AddEmployeeEmploymentHistory(BuildHistory(employee.Id, originalEmploymentStatusId,
                        employee.EmploymentStatusId, effectiveDate, UpdatedRecordReason, actor, null));
                }
                employee.InvalidateAccess();
            }
            if (employee.BiometricsId is not null &&
                !await repository.BiometricIdAssignedToEmployeeAsync(companyId, employee.BiometricsId, employee.Id, ct))
            {
                var assignment = new EmployeeBiometricIdAssignment
                {
                    CompanyId = companyId,
                    EmployeeId = employee.Id,
                    BiometricsId = employee.BiometricsId,
                    AssignedAtUtc = DateTime.UtcNow,
                    AssignedByUserId = actor
                };
                assignment.Validate();
                repository.AddEmployeeBiometricIdAssignment(assignment);
            }
            return employee;
        }, ct);

    public Task<EmployeeResponse> ChangeAssignmentAsync(Guid employeeId, EmployeeAssignmentRequest request,
        Guid? actor, CancellationToken ct) =>
        repository.WriteAsync(async () =>
        {
            var employee = await repository.GetAsync(employeeId, ct);
            await EnsurePrivateScopeAsync(employeeId, ct);
            CheckVersion(employee, request.RowVersion);
            var originalDepartmentId = employee.DepartmentId;
            var originalPositionId = employee.PositionId;
            var originalEmploymentTypeId = employee.EmploymentTypeId;
            var originalEmploymentStatusId = employee.EmploymentStatusId;
            var current = await repository.CurrentAssignmentAsync(employeeId, ct)
                ?? throw new InvalidOperationException("The employee does not have a current assignment.");

            if (current.DepartmentId == request.DepartmentId &&
                current.PositionId == request.PositionId &&
                current.SupervisorEmployeeId == request.SupervisorEmployeeId &&
                current.EmploymentTypeId == request.EmploymentTypeId)
                throw new ArgumentException("The new assignment must change the department, position, supervisor or employment type.");

            var today = Today();
            if (request.EffectiveFrom == default)
                throw new ArgumentException("Assignment effective date is required.");
            if (request.EffectiveFrom > today)
                throw new ArgumentException("Assignment effective date cannot be in the future.");
            if (request.EffectiveFrom <= current.EffectiveFrom)
                throw new ArgumentException("Assignment effective date must be after the current assignment start date.");
            if (request.EffectiveFrom < employee.CurrentEmploymentStartDate)
                throw new ArgumentException("Assignment effective date cannot precede the current employment start date.");

            var candidate = CloneForValidation(employee);
            candidate.DepartmentId = request.DepartmentId;
            candidate.PositionId = request.PositionId;
            candidate.ReportsToEmployeeId = request.SupervisorEmployeeId;
            candidate.EmploymentTypeId = request.EmploymentTypeId;
            candidate.Validate();
            await repository.ValidateReferencesAsync(candidate, originalDepartmentId, originalPositionId,
                originalEmploymentTypeId, originalEmploymentStatusId, ct);
            await ValidateSupervisorChainAsync(employee.Id, request.SupervisorEmployeeId, ct);

            var replacement = BuildAssignment(candidate, request.EffectiveFrom, request.Reason, actor, request.PersonnelActionId);
            employee.DepartmentId = request.DepartmentId;
            employee.PositionId = request.PositionId;
            employee.ReportsToEmployeeId = request.SupervisorEmployeeId;
            employee.EmploymentTypeId = request.EmploymentTypeId;
            current.Close(request.EffectiveFrom.AddDays(-1));
            repository.AddEmployeeAssignment(replacement);
            employee.InvalidateAccess();
            return employee;
        }, ct);

    public Task<EmployeeResponse> ChangeEmploymentStatusAsync(Guid employeeId, EmploymentStatusChangeRequest request,
        Guid? actor, CancellationToken ct) =>
        repository.WriteAsync(async () =>
        {
            var employee = await repository.GetAsync(employeeId, ct);
            await EnsurePrivateScopeAsync(employeeId, ct);
            CheckVersion(employee, request.RowVersion);
            var originalDepartmentId = employee.DepartmentId;
            var originalPositionId = employee.PositionId;
            var originalEmploymentTypeId = employee.EmploymentTypeId;
            var originalEmploymentStatusId = employee.EmploymentStatusId;
            if (request.EmploymentStatusId == Guid.Empty)
                throw new ArgumentException("Employment status is required.");
            if (request.EmploymentStatusId == originalEmploymentStatusId)
                throw new ArgumentException("The new employment status must differ from the current employment status.");
            var today = Today();
            if (request.EffectiveDate == default)
                throw new ArgumentException("Employment status effective date is required.");
            if (request.EffectiveDate > today)
                throw new ArgumentException("Employment status effective date cannot be in the future.");
            if (request.EffectiveDate < employee.CurrentEmploymentStartDate)
                throw new ArgumentException("Employment status effective date cannot precede the current employment start date.");
            var latestHistoryDate = await repository.LatestEmploymentStatusEffectiveDateAsync(employeeId, ct);
            if (latestHistoryDate.HasValue && request.EffectiveDate < latestHistoryDate.Value)
                throw new ArgumentException("Employment status effective date cannot precede the latest status history date.");

            var candidate = CloneForValidation(employee);
            candidate.EmploymentStatusId = request.EmploymentStatusId;
            candidate.Validate();
            await repository.ValidateReferencesAsync(candidate, originalDepartmentId, originalPositionId,
                originalEmploymentTypeId, originalEmploymentStatusId, ct);

            var movement = BuildHistory(employee.Id, originalEmploymentStatusId,
                request.EmploymentStatusId, request.EffectiveDate, request.Reason, actor, request.PersonnelActionId);
            employee.EmploymentStatusId = request.EmploymentStatusId;
            repository.AddEmployeeEmploymentHistory(movement);
            employee.InvalidateAccess();
            return employee;
        }, ct);

    public Task<EmployeeResponse> ArchiveAsync(Guid id, byte[] version, Guid actor, CancellationToken ct) =>
        repository.WriteAsync(async () =>
        {
            var employee = await repository.GetAsync(id, ct);
            await EnsurePrivateScopeAsync(id, ct);
            CheckVersion(employee, version);
            employee.Archive(actor);
            return employee;
        }, ct);

    private async Task ValidateBiometricsIdAsync(Guid companyId, Guid employeeId, string? biometricsId,
        CancellationToken ct)
    {
        if (biometricsId is null) return;
        if (await repository.EmployeeBiometricsIdExistsAsync(companyId, biometricsId, employeeId, ct))
            throw new InvalidOperationException("An employee with this biometrics ID already exists.");
        if (await repository.BiometricIdAssignedToOtherEmployeeAsync(companyId, biometricsId, employeeId, ct))
            throw new InvalidOperationException(
                "This biometrics ID was previously assigned to another employee and cannot be reused.");
    }

    private async Task EnsurePrivateScopeAsync(Guid employeeId, CancellationToken ct)
    {
        if (!await repository.IsInScopeAsync(employeeId, ReadScope("employees.private"), ct))
            throw new KeyNotFoundException();
    }

    private async Task ValidateSupervisorChainAsync(Guid employeeId, Guid? supervisorId, CancellationToken ct)
    {
        if (supervisorId == employeeId)
            throw new ArgumentException("An employee cannot supervise themselves.");
        var seen = new HashSet<Guid> { employeeId };
        var supervisor = supervisorId;
        while (supervisor.HasValue)
        {
            if (!seen.Add(supervisor.Value)) throw new ArgumentException("Supervisor assignments cannot form a cycle.");
            supervisor = await repository.SupervisorAsync(supervisor.Value, ct);
        }
    }

    private static EmployeeAssignment BuildAssignment(Employee employee, DateOnly effectiveFrom, string reason,
        Guid? actor, Guid? personnelActionId)
    {
        var assignment = new EmployeeAssignment
        {
            EmployeeId = employee.Id,
            DepartmentId = employee.DepartmentId,
            PositionId = employee.PositionId,
            SupervisorEmployeeId = employee.ReportsToEmployeeId,
            EmploymentTypeId = employee.EmploymentTypeId,
            EffectiveFrom = effectiveFrom,
            Reason = reason,
            ChangedByUserId = actor,
            PersonnelActionId = personnelActionId
        };
        assignment.Validate();
        if (employee.SeparationDate is DateOnly end) assignment.Close(end);
        return assignment;
    }

    private static EmployeeEmploymentHistory BuildHistory(Guid employeeId, Guid? previousStatusId,
        Guid newStatusId, DateOnly effectiveDate, string reason, Guid? actor, Guid? personnelActionId)
    {
        var history = new EmployeeEmploymentHistory
        {
            EmployeeId = employeeId,
            PreviousStatusId = previousStatusId,
            NewStatusId = newStatusId,
            EffectiveDate = effectiveDate,
            Reason = reason,
            ChangedByUserId = actor,
            PersonnelActionId = personnelActionId
        };
        history.Validate();
        return history;
    }

    private static Employee CloneForValidation(Employee employee) => new()
    {
        Id = employee.Id,
        CompanyId = employee.CompanyId,
        BiometricsId = employee.BiometricsId,
        EmployeeNumber = employee.EmployeeNumber,
        FirstName = employee.FirstName,
        MiddleName = employee.MiddleName,
        LastName = employee.LastName,
        NameSuffix = employee.NameSuffix,
        PreferredName = employee.PreferredName,
        DateOfBirth = employee.DateOfBirth,
        SexCode = employee.SexCode,
        CivilStatusCode = employee.CivilStatusCode,
        NationalityCode = employee.NationalityCode,
        WorkEmail = employee.WorkEmail,
        WorkPhone = employee.WorkPhone,
        WorkPhoneExtension = employee.WorkPhoneExtension,
        ProfilePhoto = employee.ProfilePhoto,
        DepartmentId = employee.DepartmentId,
        PositionId = employee.PositionId,
        ReportsToEmployeeId = employee.ReportsToEmployeeId,
        WorkLocationId = employee.WorkLocationId,
        EmploymentTypeId = employee.EmploymentTypeId,
        EmploymentStatusId = employee.EmploymentStatusId,
        OriginalHireDate = employee.OriginalHireDate,
        CurrentEmploymentStartDate = employee.CurrentEmploymentStartDate,
        RegularizationDate = employee.RegularizationDate,
        SeparationDate = employee.SeparationDate,
        SeparationReasonId = employee.SeparationReasonId
    };

    private static void CheckVersion(Employee employee, byte[]? version)
    {
        if (employee.IsArchived) throw new ArgumentException("Archived employee records are read-only.");
        if (version is null || !employee.RowVersion.SequenceEqual(version))
            throw new StaleRecordException();
    }
}

public sealed class StaleRecordException : Exception;
