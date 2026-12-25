using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class EmploymentTypeService(IOrganizationRepository repository)
{
    public Task<List<EmploymentTypeResponse>> ListAsync(CancellationToken ct) => repository.EmploymentTypesListAsync(ct);

    public Task<EmploymentTypeResponse> GetAsync(Guid id, CancellationToken ct) => repository.GetEmploymentTypeAsync(id, ct);

    public Task<EmploymentTypeResponse> SaveAsync(Guid? id, EmploymentTypeRequest request, CancellationToken ct) =>
        repository.WriteEmploymentTypeAsync(async () =>
        {
            var candidate = request.ToCandidate(id ?? Guid.NewGuid());
            candidate.Validate();

            EmploymentType? existing = null;
            var wasActive = false;
            if (id.HasValue)
            {
                existing = await repository.GetEmploymentTypeEntityAsync(id.Value, ct);
                if (request.RowVersion is null || !existing.RowVersion.SequenceEqual(request.RowVersion))
                    throw new StaleRecordException();
                wasActive = existing.IsActive;
            }

            if (await repository.EmploymentTypeCodeExistsAsync(candidate.NormalizedCode, id, ct))
                throw new InvalidOperationException("An employment type with this code already exists.");
            if (await repository.EmploymentTypeNameExistsAsync(candidate.Name.ToUpperInvariant(), id, ct))
                throw new InvalidOperationException("An employment type with this name already exists.");

            if (existing is not null && wasActive && !candidate.IsActive)
                await EnsureCanDeactivateAsync(candidate.Id, ct);

            if (existing is null)
            {
                repository.AddEmploymentType(candidate);
                return candidate;
            }

            existing.Code = candidate.Code;
            existing.Name = candidate.Name;
            existing.Description = candidate.Description;
            existing.IsActive = candidate.IsActive;
            existing.SortOrder = candidate.SortOrder;
            existing.Validate();
            return existing;
        }, ct);

    public Task<EmploymentTypeResponse> SetStatusAsync(Guid id, EmploymentTypeStatusRequest request, CancellationToken ct) =>
        repository.WriteEmploymentTypeAsync(async () =>
        {
            var employmentType = await repository.GetEmploymentTypeEntityAsync(id, ct);
            if (request.RowVersion is null || !employmentType.RowVersion.SequenceEqual(request.RowVersion))
                throw new StaleRecordException();
            var next = request.IsActive!.Value;
            if (employmentType.IsActive == next) return employmentType;
            if (!next) await EnsureCanDeactivateAsync(id, ct);
            employmentType.IsActive = next;
            return employmentType;
        }, ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var employmentType = await repository.GetEmploymentTypeEntityAsync(id, ct);
        if (await repository.EmploymentTypeReferencedAsync(id, ct))
            throw new InvalidOperationException("Employment types referenced by employee records cannot be deleted. Deactivate it instead.");
        await repository.DeleteEmploymentTypeAsync(employmentType, ct);
    }

    private async Task EnsureCanDeactivateAsync(Guid id, CancellationToken ct)
    {
        if (await repository.EmploymentTypeActiveEmployeeCountAsync(id, ct) > 0)
            throw new InvalidOperationException("Reassign active employees before deactivating this employment type.");
    }
}

public sealed class EmploymentStatusService(IOrganizationRepository repository)
{
    public Task<List<EmploymentStatusResponse>> ListAsync(CancellationToken ct) => repository.EmploymentStatusesListAsync(ct);

    public Task<EmploymentStatusResponse> GetAsync(Guid id, CancellationToken ct) => repository.GetEmploymentStatusAsync(id, ct);

    public Task<EmploymentStatusResponse> SaveAsync(Guid? id, EmploymentStatusRequest request, CancellationToken ct) =>
        repository.WriteEmploymentStatusAsync(async () =>
        {
            var candidate = request.ToCandidate(id ?? Guid.NewGuid());
            candidate.Validate();

            EmploymentStatus? existing = null;
            var wasActive = false;
            if (id.HasValue)
            {
                existing = await repository.GetEmploymentStatusEntityAsync(id.Value, ct);
                if (request.RowVersion is null || !existing.RowVersion.SequenceEqual(request.RowVersion))
                    throw new StaleRecordException();
                wasActive = existing.IsActive;
            }

            if (await repository.EmploymentStatusCodeExistsAsync(candidate.NormalizedCode, id, ct))
                throw new InvalidOperationException("An employment status with this code already exists.");
            if (await repository.EmploymentStatusNameExistsAsync(candidate.Name.ToUpperInvariant(), id, ct))
                throw new InvalidOperationException("An employment status with this name already exists.");

            var allowed = (request.AllowedTransitionIds ?? []).Distinct().ToArray();
            if (allowed.Contains(candidate.Id))
                throw new ArgumentException("An employment status cannot transition to itself.");
            var statusIds = await repository.EmploymentStatusIdsAsync(ct);
            if (allowed.Any(targetId => !statusIds.Contains(targetId)))
                throw new ArgumentException("One or more allowed transition statuses do not exist.");

            if (existing is not null && wasActive && !candidate.IsActive)
                await EnsureCanDeactivateAsync(candidate.Id, ct);

            if (existing is null)
            {
                repository.AddEmploymentStatus(candidate);
                await repository.SyncEmploymentStatusTransitionsAsync(candidate.Id, allowed, ct);
                return candidate;
            }

            existing.Code = candidate.Code;
            existing.Name = candidate.Name;
            existing.Description = candidate.Description;
            existing.AllowsAccess = candidate.AllowsAccess;
            existing.IsActive = candidate.IsActive;
            existing.SortOrder = candidate.SortOrder;
            existing.Validate();
            await repository.SyncEmploymentStatusTransitionsAsync(existing.Id, allowed, ct);
            return existing;
        }, ct);

    public Task<EmploymentStatusResponse> SetStatusAsync(Guid id, EmploymentStatusStateRequest request, CancellationToken ct) =>
        repository.WriteEmploymentStatusAsync(async () =>
        {
            var employmentStatus = await repository.GetEmploymentStatusEntityAsync(id, ct);
            if (request.RowVersion is null || !employmentStatus.RowVersion.SequenceEqual(request.RowVersion))
                throw new StaleRecordException();
            var next = request.IsActive!.Value;
            if (employmentStatus.IsActive == next) return employmentStatus;
            if (!next) await EnsureCanDeactivateAsync(id, ct);
            employmentStatus.IsActive = next;
            return employmentStatus;
        }, ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var employmentStatus = await repository.GetEmploymentStatusEntityAsync(id, ct);
        if (await repository.EmploymentStatusReferencedAsync(id, ct))
            throw new InvalidOperationException("Employment statuses referenced by employee records cannot be deleted. Deactivate it instead.");
        await repository.DeleteEmploymentStatusAsync(employmentStatus, ct);
    }

    private async Task EnsureCanDeactivateAsync(Guid id, CancellationToken ct)
    {
        if (await repository.EmploymentStatusActiveEmployeeCountAsync(id, ct) > 0)
            throw new InvalidOperationException("Reassign active employees before deactivating this employment status.");
    }
}
