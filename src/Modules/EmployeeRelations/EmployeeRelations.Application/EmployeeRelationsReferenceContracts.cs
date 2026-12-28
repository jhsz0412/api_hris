using System.ComponentModel.DataAnnotations;
using EmployeeRelations.Domain;

namespace EmployeeRelations.Application;

public static class EmployeeRelationsPermissions
{
    public const string ReferencesRead = "employee-relations.references.read";
    public const string ReferencesManage = "employee-relations.references.manage";
}

public sealed record EmployeeRelationsActor(Guid CompanyId, Guid UserId, Guid? EmployeeId);

public interface IEmployeeRelationsAccess
{
    EmployeeRelationsActor RequireCompany(string permission, bool write);
}

public sealed record EmployeeRelationsReferenceResponse(Guid Id, string Code, string Name, string? Description,
    bool IsActive, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, byte[] RowVersion);

public sealed record EmployeeRelationsReferenceInput([Required] string Code, [Required] string Name,
    string? Description, bool IsActive, byte[]? RowVersion);

public sealed record EmployeeRelationsReferenceStatusInput([Required] bool? IsActive, [Required] byte[] RowVersion);

public enum EmployeeRelationsReferenceKind
{
    IncidentTypes,
    ViolationClassifications,
    SeverityLevels,
    DisciplinaryActionTypes,
    CaseClosureReasons
}

public interface IEmployeeRelationsReferenceRepository
{
    Task<EmployeeRelationsReferenceRecord[]> ListAsync(EmployeeRelationsReferenceKind kind, Guid companyId, CancellationToken ct);
    Task<EmployeeRelationsReferenceRecord?> GetAsync(EmployeeRelationsReferenceKind kind, Guid companyId, Guid id, bool track, CancellationToken ct);
    Task<bool> CodeExistsAsync(EmployeeRelationsReferenceKind kind, Guid companyId, string normalizedCode, Guid? exceptId, CancellationToken ct);
    void Add(EmployeeRelationsReferenceKind kind, EmployeeRelationsReferenceRecord item);
    Task<T> WriteAsync<T>(Guid companyId, string resource, Func<Task<T>> change, CancellationToken ct);
}
