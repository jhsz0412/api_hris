using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class EmployeeService(
    IOrganizationRepository repository,
    IEmployeeReadScopeResolver? scopeResolver = null)
{
    private EmployeeReadScope ReadScope() => scopeResolver?.Resolve() ?? EmployeeReadScope.Global;

    public Task<IEnumerable<EmployeeResponse>> ListAsync(bool includeArchived, bool privateAccess, CancellationToken ct) =>
        ListCoreAsync(includeArchived, privateAccess, ct);

    private async Task<IEnumerable<EmployeeResponse>> ListCoreAsync(bool includeArchived, bool privateAccess,
        CancellationToken ct) =>
        await repository.EmployeesReadAsync(includeArchived, privateAccess, ReadScope(), ct);

    public Task<EmployeePageResponse> DirectoryAsync(EmployeeDirectoryQuery query, bool privateAccess, CancellationToken ct)
    {
        query.Validate();
        return repository.EmployeeDirectoryAsync(query, privateAccess, ReadScope(), ct);
    }

    public async Task<EmployeeResponse> GetAsync(Guid id, bool privateAccess, CancellationToken ct) =>
        await repository.GetEmployeeReadAsync(id, privateAccess, ReadScope(), ct) ?? throw new KeyNotFoundException();

    public Task<EmployeeResponse> SaveAsync(Guid? id, EmployeeRequest request, CancellationToken ct) =>
        repository.WriteAsync(async () =>
        {
            var employee = id.HasValue ? await repository.GetAsync(id.Value, ct) : new Employee();
            Guid? originalDepartmentId = null;
            Guid? originalPositionId = null;
            Guid? originalEmploymentTypeId = null;
            Guid? originalEmploymentStatusId = null;
            if (id.HasValue)
            {
                CheckVersion(employee, request.RowVersion);
                originalDepartmentId = employee.DepartmentId;
                originalPositionId = employee.PositionId;
                originalEmploymentTypeId = employee.EmploymentTypeId;
                originalEmploymentStatusId = employee.EmploymentStatusId;
            }
            var candidateNumber = request.EmployeeNumber?.Trim();
            if (!string.IsNullOrWhiteSpace(candidateNumber) &&
                await repository.EmployeeNumberExistsAsync(candidateNumber.ToUpperInvariant(), id, ct))
                throw new InvalidOperationException("An employee with this employee number already exists.");
            request.Apply(employee);
            await repository.ValidateReferencesAsync(employee, originalDepartmentId, originalPositionId,
                originalEmploymentTypeId, originalEmploymentStatusId, ct);
            var seen = new HashSet<Guid> { employee.Id };
            var supervisor = employee.ReportsToEmployeeId;
            while (supervisor.HasValue)
            {
                if (!seen.Add(supervisor.Value)) throw new ArgumentException("Supervisor assignments cannot form a cycle.");
                supervisor = await repository.SupervisorAsync(supervisor.Value, ct);
            }
            if (!id.HasValue) repository.Add(employee);
            else employee.InvalidateAccess();
            return employee;
        }, ct);

    public Task<EmployeeResponse> ArchiveAsync(Guid id, byte[] version, Guid actor, CancellationToken ct) =>
        repository.WriteAsync(async () =>
        {
            var employee = await repository.GetAsync(id, ct);
            CheckVersion(employee, version);
            employee.Archive(actor);
            return employee;
        }, ct);

    private static void CheckVersion(Employee employee, byte[]? version)
    {
        if (employee.IsArchived) throw new ArgumentException("Archived employee records are read-only.");
        if (version is null || !employee.RowVersion.SequenceEqual(version))
            throw new StaleRecordException();
    }
}

public sealed class StaleRecordException : Exception;
