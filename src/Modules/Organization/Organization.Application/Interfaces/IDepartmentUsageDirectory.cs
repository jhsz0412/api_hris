namespace Organization.Application.Interfaces;

/// <summary>
/// Cross-module adapter supplied by the API host so Organization can check
/// whether another module still references a department without taking a
/// project reference on that module.
/// </summary>
public interface IDepartmentUsageDirectory
{
    Task<bool> IsReferencedByIdentityAsync(Guid departmentId, CancellationToken ct);
}
