using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class EmployeeService(IOrganizationRepository repository)
{
    public async Task<IEnumerable<EmployeeResponse>> ListAsync(bool includeArchived, bool privateAccess, CancellationToken ct)
    {
        var employees = await repository.EmployeesAsync(includeArchived, ct);
        var typeNames = await repository.EmploymentTypeNamesAsync(ct);
        var statusNames = await repository.EmploymentStatusNamesAsync(ct);
        return employees.Select(e => EmployeeResponse.From(e, privateAccess,
            typeNames.GetValueOrDefault(e.EmploymentTypeId),
            statusNames.GetValueOrDefault(e.EmploymentStatusId)));
    }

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
