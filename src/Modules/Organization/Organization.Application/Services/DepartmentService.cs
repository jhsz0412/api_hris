using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class DepartmentService(IOrganizationRepository repository, IDepartmentUsageDirectory usage)
{
    public Task<List<DepartmentResponse>> ListAsync(CancellationToken ct) => repository.DepartmentsAsync(ct);

    public Task<DepartmentResponse> GetAsync(Guid id, CancellationToken ct) => repository.GetDepartmentAsync(id, ct);

    public Task<DepartmentResponse> SaveAsync(Guid? id, DepartmentRequest request, CancellationToken ct) =>
        repository.WriteDepartmentAsync(async () =>
        {
            var candidate = request.ToCandidate(id ?? Guid.NewGuid());
            candidate.Validate();

            Department? existing = null;
            Guid? originalParentId = null;
            var wasActive = false;
            if (id.HasValue)
            {
                existing = await repository.GetDepartmentEntityAsync(id.Value, ct);
                if (request.RowVersion is null || !existing.RowVersion.SequenceEqual(request.RowVersion))
                    throw new StaleRecordException();
                originalParentId = existing.ParentDepartmentId;
                wasActive = existing.IsActive;
            }

            if (await repository.DepartmentCodeExistsAsync(candidate.NormalizedCode, id, ct))
                throw new InvalidOperationException("A department with this code already exists.");
            if (await repository.DepartmentNameExistsAsync(candidate.Name.ToUpperInvariant(), id, ct))
                throw new InvalidOperationException("A department with this name already exists.");

            if (candidate.ParentDepartmentId is Guid parentId)
            {
                var hierarchy = await repository.DepartmentHierarchyAsync(ct);
                var byId = hierarchy.ToDictionary(d => d.Id);
                if (parentId == candidate.Id || !byId.TryGetValue(parentId, out var parent))
                    throw new ArgumentException("Invalid parent department.");
                var parentChanged = !id.HasValue || originalParentId != parentId;
                if ((parentChanged || candidate.IsActive) && !parent.IsActive)
                    throw new ArgumentException("Parent department must be active.");
                var seen = new HashSet<Guid> { candidate.Id };
                Guid? cursor = parentId;
                while (cursor.HasValue)
                {
                    if (!seen.Add(cursor.Value))
                        throw new ArgumentException("Department hierarchy cannot contain a cycle.");
                    cursor = byId.TryGetValue(cursor.Value, out var node) ? node.ParentDepartmentId : null;
                }
            }

            if (candidate.DepartmentHeadEmployeeId is Guid headId &&
                !await repository.IsEligibleDepartmentHeadAsync(headId, ct))
                throw new ArgumentException("Department head must be an active, non-archived employee.");

            if (id.HasValue && wasActive && !candidate.IsActive)
                await EnsureCanDeactivateAsync(candidate.Id, ct);

            if (existing is null)
            {
                repository.AddDepartment(candidate);
                return candidate;
            }

            existing.Code = candidate.Code;
            existing.Name = candidate.Name;
            existing.Description = candidate.Description;
            existing.ParentDepartmentId = candidate.ParentDepartmentId;
            existing.DepartmentHeadEmployeeId = candidate.DepartmentHeadEmployeeId;
            existing.IsActive = candidate.IsActive;
            existing.SortOrder = candidate.SortOrder;
            existing.Validate();
            return existing;
        }, ct);

    public Task<DepartmentResponse> SetStatusAsync(Guid id, DepartmentStatusRequest request, CancellationToken ct) =>
        repository.WriteDepartmentAsync(async () =>
        {
            var department = await repository.GetDepartmentEntityAsync(id, ct);
            if (!department.RowVersion.SequenceEqual(request.RowVersion)) throw new StaleRecordException();
            var next = request.IsActive!.Value;
            if (department.IsActive == next) return department;
            if (!next)
            {
                await EnsureCanDeactivateAsync(id, ct);
            }
            else if (department.ParentDepartmentId is Guid parentId)
            {
                var hierarchy = await repository.DepartmentHierarchyAsync(ct);
                var parent = hierarchy.SingleOrDefault(d => d.Id == parentId);
                if (parent is null || !parent.IsActive)
                    throw new ArgumentException("Activate the parent department first.");
            }
            department.IsActive = next;
            return department;
        }, ct);

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var department = await repository.GetDepartmentEntityAsync(id, ct);
        var state = await repository.DepartmentUsageAsync(id, ct);
        if (state.HasChildren)
            throw new InvalidOperationException("Move or delete child departments first.");
        if (state.HasAssignments)
            throw new InvalidOperationException("Remove or delete department-position assignments before deleting this department.");
        if (state.HasAnyEmployees)
            throw new InvalidOperationException("Departments with employee records cannot be deleted. Deactivate it instead.");
        if (await usage.IsReferencedByIdentityAsync(id, ct))
            throw new InvalidOperationException("Department is assigned to user or service account access scopes. Remove those scopes first.");
        await repository.DeleteDepartmentAsync(department, ct);
    }

    private async Task EnsureCanDeactivateAsync(Guid id, CancellationToken ct)
    {
        var state = await repository.DepartmentUsageAsync(id, ct);
        if (state.HasActiveChildren)
            throw new InvalidOperationException("Deactivate or move active child departments first.");
        if (state.HasActiveEmployees)
            throw new InvalidOperationException("Reassign active employees before deactivating this department.");
        if (state.HasActiveAssignments)
            throw new InvalidOperationException("Deactivate or remove active department-position assignments before deactivating this department.");
    }
}
