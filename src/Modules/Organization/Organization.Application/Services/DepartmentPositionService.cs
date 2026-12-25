using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class DepartmentPositionService(IOrganizationRepository repository)
{
    public Task<List<DepartmentPositionResponse>> ListAsync(Guid? departmentId, Guid? positionId, CancellationToken ct) =>
        repository.DepartmentPositionsAsync(departmentId, positionId, ct);

    public Task<DepartmentPositionResponse> GetAsync(Guid id, CancellationToken ct) =>
        repository.GetDepartmentPositionAsync(id, ct);

    public Task<DepartmentPositionResponse> SaveAsync(Guid? id, DepartmentPositionRequest request, CancellationToken ct) =>
        repository.WriteDepartmentPositionAsync(async () =>
        {
            var candidate = request.ToCandidate(id ?? Guid.NewGuid());
            candidate.Validate();

            DepartmentPosition? existing = null;
            Guid? originalDepartmentId = null;
            Guid? originalPositionId = null;
            var wasActive = false;
            if (id.HasValue)
            {
                existing = await repository.GetDepartmentPositionEntityAsync(id.Value, ct);
                if (request.RowVersion is null || !existing.RowVersion.SequenceEqual(request.RowVersion))
                    throw new StaleRecordException();
                originalDepartmentId = existing.DepartmentId;
                originalPositionId = existing.PositionId;
                wasActive = existing.IsActive;
            }

            var department = await repository.FindDepartmentAsync(candidate.DepartmentId, ct)
                ?? throw new ArgumentException("Invalid department.");
            var position = await repository.FindPositionAsync(candidate.PositionId, ct)
                ?? throw new ArgumentException("Invalid position.");

            if (await repository.DepartmentPositionExistsAsync(candidate.DepartmentId, candidate.PositionId, id, ct))
                throw new InvalidOperationException("This position is already assigned to this department.");

            var pairChanged = !id.HasValue || originalDepartmentId != candidate.DepartmentId ||
                originalPositionId != candidate.PositionId;

            if (existing is not null && pairChanged)
            {
                var previous = await repository.DepartmentPositionUsageAsync(
                    existing.DepartmentId, existing.PositionId, ct);
                if (previous.HasAnyEmployees)
                    throw new InvalidOperationException(
                        "Department-position assignments with employee records cannot be changed. Deactivate it and create a new assignment.");
            }

            if (pairChanged || candidate.IsActive)
            {
                if (!department.IsActive)
                    throw new ArgumentException("Department must be active.");
                if (!position.IsActive)
                    throw new ArgumentException("Position must be active.");
            }

            if (existing is not null && wasActive && !candidate.IsActive)
                await EnsureCanDeactivateAsync(candidate.DepartmentId, candidate.PositionId, ct);

            if (existing is null)
            {
                repository.AddDepartmentPosition(candidate);
                return candidate;
            }

            existing.DepartmentId = candidate.DepartmentId;
            existing.PositionId = candidate.PositionId;
            existing.AuthorizedHeadcount = candidate.AuthorizedHeadcount;
            existing.IsActive = candidate.IsActive;
            existing.Validate();
            return existing;
        }, ct);

    public Task<DepartmentPositionResponse> SetStatusAsync(Guid id, DepartmentPositionStatusRequest request, CancellationToken ct) =>
        repository.WriteDepartmentPositionAsync(async () =>
        {
            var assignment = await repository.GetDepartmentPositionEntityAsync(id, ct);
            if (!assignment.RowVersion.SequenceEqual(request.RowVersion)) throw new StaleRecordException();
            var next = request.IsActive!.Value;
            if (assignment.IsActive == next) return assignment;
            if (!next)
            {
                await EnsureCanDeactivateAsync(assignment.DepartmentId, assignment.PositionId, ct);
            }
            else
            {
                var department = await repository.FindDepartmentAsync(assignment.DepartmentId, ct);
                if (department is null || !department.IsActive)
                    throw new ArgumentException("Activate the department first.");
                var position = await repository.FindPositionAsync(assignment.PositionId, ct);
                if (position is null || !position.IsActive)
                    throw new ArgumentException("Activate the position first.");
            }
            assignment.IsActive = next;
            return assignment;
        }, ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var assignment = await repository.GetDepartmentPositionEntityAsync(id, ct);
        var state = await repository.DepartmentPositionUsageAsync(assignment.DepartmentId, assignment.PositionId, ct);
        if (state.HasAnyEmployees)
            throw new InvalidOperationException(
                "Department-position assignments with employee records cannot be deleted. Deactivate it instead.");
        await repository.DeleteDepartmentPositionAsync(assignment, ct);
    }

    private async Task EnsureCanDeactivateAsync(Guid departmentId, Guid positionId, CancellationToken ct)
    {
        var state = await repository.DepartmentPositionUsageAsync(departmentId, positionId, ct);
        if (state.HasActiveEmployees)
            throw new InvalidOperationException("Reassign active employees before deactivating this department-position assignment.");
    }
}
