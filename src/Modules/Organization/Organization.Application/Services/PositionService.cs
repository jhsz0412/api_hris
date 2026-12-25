using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class PositionService(IOrganizationRepository repository)
{
    public Task<List<PositionResponse>> ListAsync(CancellationToken ct) => repository.PositionsListAsync(ct);

    public Task<PositionResponse> GetAsync(Guid id, CancellationToken ct) => repository.GetPositionAsync(id, ct);

    public Task<PositionResponse> SaveAsync(Guid? id, PositionRequest request, CancellationToken ct) =>
        repository.WritePositionAsync(async () =>
        {
            var candidate = request.ToCandidate(id ?? Guid.NewGuid());
            candidate.Validate();

            Position? existing = null;
            var wasActive = false;
            if (id.HasValue)
            {
                existing = await repository.GetPositionEntityAsync(id.Value, ct);
                if (request.RowVersion is null || !existing.RowVersion.SequenceEqual(request.RowVersion))
                    throw new StaleRecordException();
                wasActive = existing.IsActive;
            }

            if (await repository.PositionCodeExistsAsync(candidate.NormalizedCode, id, ct))
                throw new InvalidOperationException("A position with this code already exists.");
            if (await repository.PositionTitleExistsAsync(candidate.Title.ToUpperInvariant(), id, ct))
                throw new InvalidOperationException("A position with this title already exists.");

            if (id.HasValue && wasActive && !candidate.IsActive)
                await EnsureCanDeactivateAsync(candidate.Id, ct);

            if (existing is null)
            {
                repository.AddPosition(candidate);
                return candidate;
            }

            existing.Code = candidate.Code;
            existing.Title = candidate.Title;
            existing.Description = candidate.Description;
            existing.JobLevel = candidate.JobLevel;
            existing.JobClassification = candidate.JobClassification;
            existing.IsActive = candidate.IsActive;
            existing.Validate();
            return existing;
        }, ct);

    public Task<PositionResponse> SetStatusAsync(Guid id, PositionStatusRequest request, CancellationToken ct) =>
        repository.WritePositionAsync(async () =>
        {
            var position = await repository.GetPositionEntityAsync(id, ct);
            if (!position.RowVersion.SequenceEqual(request.RowVersion)) throw new StaleRecordException();
            var next = request.IsActive!.Value;
            if (position.IsActive == next) return position;
            if (!next)
                await EnsureCanDeactivateAsync(id, ct);
            position.IsActive = next;
            return position;
        }, ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var position = await repository.GetPositionEntityAsync(id, ct);
        var state = await repository.PositionUsageAsync(id, ct);
        if (state.HasAssignments)
            throw new InvalidOperationException("Remove or delete department-position assignments before deleting this position.");
        if (state.HasAnyEmployees)
            throw new InvalidOperationException("Positions held by employee records cannot be deleted. Deactivate it instead.");
        await repository.DeletePositionAsync(position, ct);
    }

    private async Task EnsureCanDeactivateAsync(Guid id, CancellationToken ct)
    {
        var state = await repository.PositionUsageAsync(id, ct);
        if (state.HasActiveEmployees)
            throw new InvalidOperationException("Reassign active employees before deactivating this position.");
        if (state.HasActiveAssignments)
            throw new InvalidOperationException("Deactivate or remove active department-position assignments before deactivating this position.");
    }
}
